using System.Text;

namespace Bakery.Tests;

/// <summary>T-BK-01: the CSV format; BK-R33: atomic saves and unreadable files; BK-R35: the lock.</summary>
public sealed class StorageTests
{
    private static byte[] Csv(string text) => [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\r\n"))];

    [Fact]
    public void TheSampleFilesAreWrittenAsTheyWereRead()
    {
        byte[] Read(string file) => File.ReadAllBytes(Path.Combine(Kit.SampleFolder, file));
        Assert.Equal(Read("customers.csv"), DataFiles.Customers.Write(DataFiles.Customers.Read(Read("customers.csv"))));
        Assert.Equal(Read("products.csv"), DataFiles.Products.Write(DataFiles.Products.Read(Read("products.csv"))));
        Assert.Equal(Read("payment_terms.csv"), DataFiles.PaymentTerms.Write(DataFiles.PaymentTerms.Read(Read("payment_terms.csv"))));
    }

    [Fact]
    public void TheGeneratedFilesAreWrittenAsTheyWereRead()
    {
        using var sample = new SampleStore();
        foreach ((string file, byte[] content) in DataFiles.Changes(null, sample.Data))
            Assert.True(content.SequenceEqual(File.ReadAllBytes(sample.Folder.File(file))), file);
    }

    [Fact]
    public void QuotesCommasLineBreaksUmlautsAndUnknownColumnsSurvive()
    {
        byte[] content = Csv(""""
            code,farbe,description,net_days,discount_percent,discount_days,active,"a ""b"", c"
            X1,grün,"Sofort, „bar“ ""hier""",0,2.5,0,true,
            X2,,"zwei
            Zeilen",14,0,0,false,""

            """");
        TableContent<PaymentTerm> table = DataFiles.PaymentTerms.Read(content);
        Assert.Equal("Sofort, „bar“ \"hier\"", table.Items[0].Description);
        Assert.Equal(2.5m, table.Items[0].DiscountPercent);
        Assert.Equal("zwei\r\nZeilen", table.Items[1].Description);
        Assert.Equal(["farbe", "a \"b\", c"], table.ExtraHeader);

        // Known columns in their order, the unknown ones behind; null stays empty, "" stays quoted.
        string expected = """"
            code,description,net_days,discount_percent,discount_days,active,farbe,"a ""b"", c"
            X1,"Sofort, „bar“ ""hier""",0,2.5,0,true,grün,
            X2,"zwei
            Zeilen",14,0,0,false,,""

            """";
        byte[] written = DataFiles.PaymentTerms.Write(table);
        Assert.Equal(Csv(expected), written);
        Assert.Equal(written, DataFiles.PaymentTerms.Write(DataFiles.PaymentTerms.Read(written)));
    }

    [Fact]
    public void AnUnknownColumnSurvivesASaveOfTheApplication()
    {
        using var folder = new TempFolder();
        SampleData.Reset(folder.FullPath, Kit.SampleFolder, Kit.Today, Kit.NoPdf);
        string[] lines = File.ReadAllLines(folder.File("customers.csv"));
        File.WriteAllLines(folder.File("customers.csv"), lines.Select((l, i) => l + (i == 0 ? ",lieblingssorte" : i == 1 ? ",Mohn" : ",")), new UTF8Encoding(true));
        using BakeryStore store = BakeryStore.Open(folder.FullPath, new FixedClock(Kit.Now));
        Customer customer = store.Data.Customer(10001)!;
        Assert.Empty(store.SaveCustomer(CustomerDraft.From(customer) with { Note = "neu" }, customer));
        Assert.Contains(",neu,Mohn\r\n", folder.Text("customers.csv"));
    }

    [Theory]
    [InlineData("code,description\r\nA,B\r\n", 1, "fehlt")]
    [InlineData("code,description,net_days,discount_percent,discount_days,active\r\nA,B,0,0,0,true\r\nC,D,zwei,0,0,true\r\n", 3, "net_days")]
    [InlineData("code,description,net_days,discount_percent,discount_days,active\r\nA,B,0,0,0,true,x\r\n", 2, "7 statt 6")]
    [InlineData("code,description,net_days,discount_percent,discount_days,active\r\nA,\"B\r\nb\",0,0,0,true\r\nA,C,0,0,0,true\r\n", 4, "mehrfach")]
    [InlineData("code,description,net_days,discount_percent,discount_days,active\r\n\r\nA,\"B", 3, "Anführungszeichen")]
    [InlineData("code,description,net_days,discount_percent,discount_days,active\r\nA,B,0,0,0,ja\r\n", 2, "true")]
    [InlineData("", 1, "Kopfzeile")]
    public void AFileThatCannotBeReadNamesTheFileAndTheLine(string content, int line, string part)
    {
        using var folder = new TempFolder();
        SampleData.Reset(folder.FullPath, Kit.SampleFolder, Kit.Today, Kit.NoPdf);
        File.WriteAllBytes(folder.File("payment_terms.csv"), Csv(content));
        using BakeryStore store = BakeryStore.Open(folder.FullPath, new FixedClock(Kit.Now));
        Assert.True(store.IsReadOnly);
        Assert.StartsWith("payment_terms.csv, Zeile " + line + ":", store.ReadOnlyReason);
        Assert.Contains(part, store.ReadOnlyReason);
        Assert.NotEmpty(store.Data.Customers);   // the rest can be looked at
        Customer customer = store.Data.Customers[0];
        // Nothing is written, also not to a file that can be read (BK-R33).
        Assert.Throws<RuleException>(() => store.SaveCompany(store.Data.Company with { Name = "x" }));
        Assert.Throws<RuleException>(() => store.Delete(customer with { CustomerNo = 1 }));
    }

    [Fact]
    public void AMissingFileALineWithoutItsOrderAndBrokenJsonAreErrors()
    {
        using var folder = new TempFolder();
        SampleData.Reset(folder.FullPath, Kit.SampleFolder, Kit.Today, Kit.NoPdf);
        File.Delete(folder.File("products.csv"));
        File.WriteAllText(folder.File("company.json"), "{\n \"name\": \n}");
        File.WriteAllBytes(folder.File("order_lines.csv"), Csv(string.Join(",", DataFiles.OrderLines.Columns) + "\nA-1,1,1101,x,Stück,1,1.00,7,false\n"));
        using BakeryStore store = BakeryStore.Open(folder.FullPath, new FixedClock(Kit.Now));
        Assert.Contains("products.csv: Die Datei fehlt.", store.ReadOnlyReason);
        Assert.Contains("company.json, Zeile 3", store.ReadOnlyReason);
        Assert.Contains("„A-1“", store.ReadOnlyReason);
    }

    [Fact]
    public void EachSaveKeepsThePreviousVersion()
    {
        using var sample = new SampleStore();
        string before = sample.Folder.Text("products.csv");
        Product product = sample.Data.Product(1101)!;
        Assert.Empty(sample.Store.SaveProduct(ProductDraft.From(product) with { UnitPrice = "2,35" }, product));
        Assert.Contains("1101,Blaubeer-Muffin,Muffin,Stück,2.35,7,true", sample.Folder.Text("products.csv"));
        Assert.Equal(before, sample.Folder.Text("products.csv.bak"));
        Assert.Empty(Directory.GetFiles(sample.Folder.FullPath, "*.tmp"));
        Assert.False(File.Exists(sample.Folder.File(".commit")));
    }

    [Fact]
    public void AFileThatCannotBeReplacedUndoesTheWholeSave()
    {
        using var sample = new SampleStore();
        Order ready = sample.Any(OrderState.Ready);
        BakeryData before = sample.Data;
        Dictionary<string, byte[]> files = DataFiles.Names.ToDictionary(n => n, n => File.ReadAllBytes(sample.Folder.File(n)));
        // orders.csv is open in a program that does not share it, as Excel does; company.json and invoices.csv come before it.
        using (new FileStream(sample.Folder.File("orders.csv"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.ThrowsAny<Exception>(() => sample.Store.CreateInvoice(ready, Kit.NoPdf));
        Assert.Same(before, sample.Data);
        foreach ((string name, byte[] content) in files) Assert.True(content.SequenceEqual(File.ReadAllBytes(sample.Folder.File(name))), name);
        Assert.False(File.Exists(sample.Folder.File(".commit")));
        Assert.Empty(Directory.GetFiles(sample.Folder.FullPath, "*.tmp", SearchOption.AllDirectories));

        // The number was not taken: the next attempt gets it.
        string expected = sample.Store.PreviewInvoice(ready).InvoiceNo;
        Assert.Equal(expected, sample.Store.CreateInvoice(ready, Kit.NoPdf).InvoiceNo);
    }

    [Fact]
    public void ACrashAfterTheCommitFileIsCompletedACrashBeforeItIsForgotten()
    {
        using var folder = new TempFolder();
        SampleData.Reset(folder.FullPath, Kit.SampleFolder, Kit.Today, Kit.NoPdf);
        string products = folder.Text("products.csv");

        // Before: only temporary files.
        File.WriteAllText(folder.File("products.csv.tmp"), "half written");
        using (BakeryStore store = BakeryStore.Open(folder.FullPath, new FixedClock(Kit.Now))) Assert.Null(store.ReadOnlyReason);
        Assert.Equal(products, folder.Text("products.csv"));
        Assert.False(File.Exists(folder.File("products.csv.tmp")));

        // After: one file had already taken its place, the other had not.
        File.WriteAllText(folder.File("products.csv.tmp"), products.Replace("Blaubeer-Muffin", "Heidelbeer-Muffin"), new UTF8Encoding(true));
        File.WriteAllText(folder.File(".commit"), "[\"company.json\",\"products.csv\"]");
        using (BakeryStore store = BakeryStore.Open(folder.FullPath, new FixedClock(Kit.Now)))
            Assert.Equal("Heidelbeer-Muffin", store.Data.Product(1101)!.Name);
        Assert.False(File.Exists(folder.File(".commit")));
    }

    [Fact]
    public void ASecondInstanceIsReadOnlyAndSaysWhoHoldsTheLock()
    {
        using var sample = new SampleStore();
        using (BakeryStore second = BakeryStore.Open(sample.Folder.FullPath, sample.Clock))
        {
            Assert.True(second.IsReadOnly);
            Assert.Contains(Environment.UserName + " an " + Environment.MachineName, second.ReadOnlyReason);
            Assert.Equal(sample.Data.Orders.Count, second.Data.Orders.Count);
        }
        // The second one's end does not free the first one's lock.
        Assert.True(File.Exists(sample.Folder.File(FolderLock.File)));
        sample.Store.Dispose();
        Assert.False(File.Exists(sample.Folder.File(FolderLock.File)));
        using BakeryStore third = BakeryStore.Open(sample.Folder.FullPath, sample.Clock);
        Assert.False(third.IsReadOnly);
    }

    [Fact]
    public void ALockLeftByACrashIsTakenOverOnlyOnThisMachine()
    {
        using var folder = new TempFolder();
        var self = new LockHolder("PC1", "eva", 10, Kit.Now, Kit.Now);
        void Leave(LockHolder holder) => File.WriteAllText(folder.File(FolderLock.File), System.Text.Json.JsonSerializer.Serialize(holder));

        Leave(new LockHolder("PC1", "adam", 11, Kit.Now, Kit.Now));
        Assert.Null(FolderLock.TryAcquire(folder.FullPath, self, _ => true, out LockHolder? holder));
        Assert.Equal("adam", holder!.User);
        using (FolderLock? taken = FolderLock.TryAcquire(folder.FullPath, self, _ => false, out _)) Assert.NotNull(taken);

        Leave(new LockHolder("PC2", "adam", 11, Kit.Now, Kit.Now));
        Assert.Null(FolderLock.TryAcquire(folder.FullPath, self, _ => false, out holder));
        Assert.Equal("PC2", holder!.Machine);

        File.WriteAllText(folder.File(FolderLock.File), "not json");
        using (FolderLock? taken = FolderLock.TryAcquire(folder.FullPath, self, _ => true, out _)) Assert.NotNull(taken);

        // A process number that Windows has given to another process since.
        using var current = System.Diagnostics.Process.GetCurrentProcess();
        Leave(new LockHolder(Environment.MachineName, "adam", current.Id, current.StartTime.AddHours(-1), Kit.Now));
        using (FolderLock? taken = FolderLock.TryAcquire(folder.FullPath, new FixedClock(Kit.Now), out _)) Assert.NotNull(taken);
    }

    [Fact]
    public void AMissingFolderIsReadOnlyAndNotCreated()
    {
        using var folder = new TempFolder();
        string missing = folder.File("missing");
        using BakeryStore store = BakeryStore.Open(missing, new FixedClock(Kit.Now));
        Assert.True(store.IsReadOnly);
        Assert.False(Directory.Exists(missing));
    }

    [Fact]
    public void CompanyDataKeepsUnknownPropertiesAndCounters()
    {
        CompanyInfo company = CompanyInfo.Read(Encoding.UTF8.GetBytes("""{ "name": "Ä & B", "farbe": "rosa", "nextOrderNumbers": { "2026": 7 } }"""));
        string written = Encoding.UTF8.GetString((company with { City = "Köln" }).Write());
        Assert.Contains("\"Ä & B\"", written);
        Assert.Contains("\"farbe\": \"rosa\"", written);
        Assert.Equal(7, CompanyInfo.Read(Encoding.UTF8.GetBytes(written)).NextOrderNumber(2026));
    }
}
