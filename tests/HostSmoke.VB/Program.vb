' T-HOST-01 and T-API-01 (test plan 4.7): an x86 VB.NET 4.8 app uses the facade as the hosts will (spec 15.1):
' one engine in a module over ReportConnection (SqlServer + WithDatabase, FromConnectionString), SetParameter(index),
' RecordSelection, ReplaceTable, RowCount, RenderPdf to a file and a stream, TryRenderPdf, Diagnostics, Validate,
' and an engine without a database that gets the host's own DataTable through SetData (AD3).
'
' Print to a missing printer (SR5001); with -preview also ShowPreview(), ShowPreview(False) and Print() with the
' print dialog, for the manual check M-02.
'
' Usage: HostSmoke.VB.exe <repository root> <output folder> [-preview]
' Server: SR_TEST_SQLSERVER (default .\SQLEXPRESS), Windows authentication.
' Exit codes: 0 passed, 1 failed, 2 SQL Server not reachable (skipped).
Imports System.Data
Imports System.Data.SqlClient
Imports System.Globalization
Imports System.IO
Imports System.Text
Imports SimpleReports
Imports SimpleReports.Data.SqlServer
Imports SimpleReports.Diagnostics
Imports SimpleReports.Pdf
Imports SimpleReports.ZugFerd

Module Program
    Private Const Database As String = "SimpleReportsHostSmoke"
    Private _failures As Integer
    Private _server As String = ".\SQLEXPRESS"
    Private _showPreview As Boolean

    ' Spec 15.1: one engine instance per application, kept in a module (Q28).
    Private Engine As ReportEngine

    Function Main(args As String()) As Integer
        If args.Length < 2 OrElse args.Length > 3 OrElse (args.Length = 3 AndAlso args(2) <> "-preview") Then
            Console.Error.WriteLine("Usage: HostSmoke.VB.exe <repository root> <output folder> [-preview]")
            Return 1
        End If
        _showPreview = args.Length = 3
        Dim root = args(0)
        Dim outDir = args(1)
        Directory.CreateDirectory(outDir)

        Dim configured = Environment.GetEnvironmentVariable("SR_TEST_SQLSERVER")
        If Not String.IsNullOrEmpty(configured) Then _server = configured

        Check(Not Environment.Is64BitProcess, "runs as a 32-bit process")

        Dim master = ConnectionString("master")
        Try
            Using c As New SqlConnection(master)
                c.Open()
            End Using
        Catch ex As SqlException
            Console.WriteLine("SKIP: SQL Server not reachable at " & _server & " (test plan 11.1): " & ex.Message)
            Return 2
        End Try

        CreateDatabase(master, Path.Combine(root, "tests", "sql", "spike.sql"))
        Try
            Run(Path.Combine(root, "samples", "spike", "orders.report.xml"), outDir)
        Catch ex As Exception
            Console.WriteLine("  FAIL unexpected " & ex.ToString())
            _failures += 1
        Finally
            Execute(master, "ALTER DATABASE [" & Database & "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [" & Database & "];")
        End Try

        Console.WriteLine(If(_failures = 0, "HostSmoke: PASSED", "HostSmoke: FAILED (" & _failures & ")"))
        Return If(_failures = 0, 0, 1)
    End Function

    Private Sub Run(reportPath As String, outDir As String)
        ' One connection for the application; the database comes from the host's configuration (H3).
        Dim connection = ReportConnection.SqlServer(_server, "master")
        Dim isTestSystem = True
        If isTestSystem Then connection = connection.WithDatabase(Database)
        Engine = New ReportEngine(connection)

        Check(Engine.Validate(reportPath).IsValid, "Validate")
        Dim report = Engine.Load(reportPath)
        report.Culture = CultureInfo.GetCultureInfo("de-DE")
        report.Now = New DateTime(2026, 11, 19, 10, 30, 0)

        ' H5: parameters by position. The report's own selection is {ord.Amount} >= {?MinAmount}.
        report.SetParameter(0, 250D)
        Check(report.RowCount = Scalar("SELECT COUNT(*) FROM orders WHERE Amount >= 250"), "RowCount with the report's selection")

        ' AD45: a parameter as the user typed it, by its declared type in the report's culture; no guessing in the host.
        Check(report.Parameters.Length = 2 AndAlso report.Parameters(0).Name = "MinAmount" AndAlso report.Parameters(1).HasDefault, "Parameters: " & report.Parameters(0).Name & " As " & report.Parameters(0).Type.ToString())
        report.SetParameterFromText(0, "1.250,50")
        Check(report.RowCount = Scalar("SELECT COUNT(*) FROM orders WHERE Amount >= 1250.50"), "SetParameterFromText ""1.250,50"" in de-DE")
        report.SetParameterFromText(0, Nothing)
        Check(report.RowCount = Scalar("SELECT COUNT(*) FROM orders WHERE Amount >= 1250.50"), "SetParameterFromText(Nothing) keeps the value")
        report.SetParameterFromText(0, "12.50")
        Dim wrongText = report.TryRenderPdf(Path.Combine(outDir, "hostsmoke_text.pdf"))
        Check(Not wrongText.Succeeded AndAlso wrongText.Diagnostics.Any(Function(d) d.Code = "SR1105"), "a text that does not convert gives SR1105 without throwing")
        report.SetParameter(0, 250D)

        ' H4: a runtime selection formula in Crystal syntax replaces the report's own.
        report.RecordSelection = "{ord.Amount} >= {?MinAmount} and {cust.Country} = 'DE' and {ord.Status} <> 'open'"
        Dim expected = Scalar("SELECT COUNT(*) FROM orders o JOIN customers c ON c.CustomerNo = o.CustomerNo " &
                              "WHERE o.Amount >= 250 AND c.Country = N'DE' AND o.Status <> N'open'")
        Check(expected > 0 AndAlso report.RowCount = expected, "RowCount with a runtime selection (" & expected & " rows)")

        Dim pdf = Path.Combine(outDir, "hostsmoke.pdf")
        report.RenderPdf(pdf)
        CheckPdf(pdf)
        File.WriteAllText(Path.Combine(outDir, "hostsmoke.pagemodel.json"), report.DumpLayout(), New UTF8Encoding(False))
        Using stream As New MemoryStream()
            report.RenderPdf(stream)
            Check(stream.Length = New FileInfo(pdf).Length, "RenderPdf(stream) writes the same PDF as RenderPdf(path)")
        End Using

        ' T-EI-06 (B1, AD47): PDF/A-3b with embedded factur-x.xml from VB.NET x86 (no-DateTime overload stamps preparedNow).
        Dim fxXml = Encoding.UTF8.GetBytes(
            "<?xml version=""1.0"" encoding=""UTF-8""?>" &
            "<rsm:CrossIndustryInvoice xmlns:rsm=""urn:un:unece:uncefact:data:standard:CrossIndustryInvoice:100"" " &
            "xmlns:ram=""urn:un:unece:uncefact:data:standard:ReusableAggregateBusinessInformationEntity:100"">" &
            "<rsm:ExchangedDocumentContext><ram:GuidelineSpecifiedDocumentContextParameter>" &
            "<ram:ID>urn:cen.eu:en16931:2017</ram:ID>" &
            "</ram:GuidelineSpecifiedDocumentContextParameter></rsm:ExchangedDocumentContext>" &
            "</rsm:CrossIndustryInvoice>")
        Dim pdfA3 = Path.Combine(outDir, "hostsmoke_facturx.pdf")
        report.RenderPdf(pdfA3, PdfOptions.ForFacturX(fxXml))
        CheckPdf(pdfA3)
        Dim pdfA3Text = Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(pdfA3))
        Check(pdfA3Text.Contains("<pdfaid:part>3</pdfaid:part>") AndAlso pdfA3Text.Contains("factur-x.xml") AndAlso pdfA3Text.Contains("<fx:ConformanceLevel>EN 16931</fx:ConformanceLevel>"),
              "RenderPdf(PdfOptions.ForFacturX) writes PDF/A-3b with factur-x.xml and EN 16931 XMP")

        ' T-EI-06 (B2, AD48): construct ZugFerdInvoice in VB.NET x86, generate CII XML & PDF/A-3b hybrid invoice.
        Dim zfInvoice As New ZugFerdInvoice With {
            .InvoiceNumber = "VB-2026-0001",
            .IssueDate = New DateTime(2026, 12, 16),
            .TypeCode = "380",
            .CurrencyCode = "EUR",
            .Profile = ZugFerdProfile.En16931,
            .Seller = New ZugFerdParty With {
                .Name = "Musterwerk GmbH",
                .Street = "Industriestr. 1",
                .PostalCode = "10115",
                .City = "Berlin",
                .CountryCode = "DE",
                .VatId = "DE123456789"
            },
            .Buyer = New ZugFerdParty With {
                .Name = "Kunde GmbH",
                .Street = "Hauptstr. 2",
                .PostalCode = "20095",
                .City = "Hamburg",
                .CountryCode = "DE"
            },
            .PaymentMeans = New ZugFerdPaymentMeans With {
                .TypeCode = "58",
                .Iban = "DE89370400440532013000"
            },
            .Lines = New ZugFerdLine() {
                New ZugFerdLine With {
                    .LineId = "1",
                    .ItemName = "Lizenz SimpleReports",
                    .Quantity = 2D,
                    .UnitCode = "C62",
                    .NetUnitPrice = 100D,
                    .TaxCategoryCode = "S",
                    .TaxRatePercent = 19D
                }
            }
        }
        Dim zfPdf = Path.Combine(outDir, "hostsmoke_zugferd.pdf")
        report.RenderPdf(zfPdf, ZugFerdWriter.ToPdfOptions(zfInvoice, 238D))
        CheckPdf(zfPdf)
        Dim zfPdfText = Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(zfPdf))
        Check(zfPdfText.Contains("<pdfaid:part>3</pdfaid:part>") AndAlso zfPdfText.Contains("factur-x.xml") AndAlso zfPdfText.Contains("<fx:ConformanceLevel>EN 16931</fx:ConformanceLevel>"),
              "RenderPdf(ZugFerdWriter.ToPdfOptions) writes hybrid ZUGFeRD PDF/A-3b from VB.NET x86")

        ' The nightly job (H8, Q28): no rows, no PDF; TryRenderPdf never throws for report errors.
        report.RecordSelection = "{ord.Amount} > 1000000"
        If report.RowCount = 0 Then
            Check(True, "RowCount = 0 for an empty selection")
        Else
            Check(False, "RowCount = 0 for an empty selection")
        End If
        report.RecordSelection = Nothing
        Dim tried = report.TryRenderPdf(Path.Combine(outDir, "hostsmoke_try.pdf"))
        Check(tried.Succeeded AndAlso tried.PageCount > 0 AndAlso tried.RowCount = Scalar("SELECT COUNT(*) FROM orders WHERE Amount >= 250"),
              "TryRenderPdf: " & tried.PageCount & " pages, " & tried.RowCount & " rows")
        tried = report.TryRenderPdf(Path.Combine(outDir, "no such folder", "x.pdf"))
        Check(Not tried.Succeeded AndAlso tried.Diagnostics.Any(Function(d) d.Code = "SR5002"), "TryRenderPdf to a missing folder gives SR5002 without throwing")

        ' FromConnectionString: the application's own SqlClient connection string.
        Dim fromString = ReportConnection.FromConnectionString(ConnectionString(Database))
        Dim second = New ReportEngine(fromString).Load(reportPath)
        second.SetParameter("MinAmount", 250D)
        Check(second.RowCount = Scalar("SELECT COUNT(*) FROM orders WHERE Amount >= 250"), "ReportConnection.FromConnectionString")

        ' AD3: an engine without a database; the host supplies its own rows as a DataTable with alias.field columns.
        Dim hostRows As New DataTable("rows")
        Using c As New SqlConnection(ConnectionString(Database))
            Using adapter As New SqlDataAdapter(
                "SELECT o.OrderNo AS [ord.OrderNo], o.CustomerNo AS [ord.CustomerNo], o.OrderDate AS [ord.OrderDate], o.Amount AS [ord.Amount], " &
                "o.Status AS [ord.Status], c.CustomerNo AS [cust.CustomerNo], c.Name AS [cust.Name], c.Country AS [cust.Country] " &
                "FROM orders o JOIN customers c ON c.CustomerNo = o.CustomerNo", c)
                adapter.Fill(hostRows)
            End Using
        End Using
        Dim offline As New ReportEngine(New ReportEngineOptions())
        Dim own = offline.Load(reportPath)
        own.Culture = CultureInfo.GetCultureInfo("de-DE")
        own.Now = report.Now
        own.SetParameter(0, 250D)
        own.SetData(hostRows)
        Check(own.RowCount = Scalar("SELECT COUNT(*) FROM orders WHERE Amount >= 250"), "SetData(DataTable): RowCount")
        Dim ownPdf = Path.Combine(outDir, "hostsmoke_setdata.pdf")
        own.RenderPdf(ownPdf)
        CheckPdf(ownPdf)
        Check(own.DumpLayout() = report.DumpLayout(), "SetData gives the same Page Model as ReportConnection")

        ' H6: the same report on another table.
        Check(report.HasTable("ORDERS") AndAlso Not report.HasTable("orders_archive"), "HasTable")
        report.ReplaceTable("orders", "orders_archive")
        report.RecordSelection = ""
        Check(report.RowCount = Scalar("SELECT COUNT(*) FROM orders_archive"), "RowCount after ReplaceTable without selection")
        Dim archivePdf = Path.Combine(outDir, "hostsmoke_archive.pdf")
        report.RenderPdf(archivePdf)
        CheckPdf(archivePdf)

        ' AD21: warnings (e.g. font substitution) are visible to the host.
        For Each d In report.Diagnostics
            Console.WriteLine("       diagnostic: " & d.ToString())
        Next

        ' Q20, WP10: print and preview from VB. A printer that is not installed is SR5001 (no paper is printed here);
        ' the preview opens only with -preview (manual check M-02), because it waits for the user.
        Try
            report.Print("SimpleReports no such printer")
            Check(False, "Print to a missing printer raises ReportException")
        Catch ex As ReportException
            Check(ex.Diagnostics(0).Code = "SR5001", "Print to a missing printer gives SR5001")
        End Try
        If _showPreview Then
            report.RecordSelection = Nothing
            report.ShowPreview()
            report.ShowPreview(False)
            report.Print()
        End If

        ' Q28: report errors raise one ReportException with diagnostics.
        report.RecordSelection = "{ord.Amout} > 1"
        Try
            Dim n = report.RowCount
            Check(False, "an unknown field raises ReportException")
        Catch ex As ReportException
            Check(ex.Diagnostics(0).Code = "SR1101", "an unknown field gives SR1101: " & ex.Diagnostics(0).Message)
            Check(report.Diagnostics.Length = ex.Diagnostics.Count, "Report.Diagnostics holds the failed call's diagnostics (AD21)")
        End Try
    End Sub

    Private Sub CheckPdf(path As String)
        Dim bytes = File.ReadAllBytes(path)
        Check(bytes.Length > 1000 AndAlso Encoding.ASCII.GetString(bytes, 0, 5) = "%PDF-",
              "PDF written: " & IO.Path.GetFileName(path) & " (" & bytes.Length & " bytes)")
    End Sub

    Private Function ConnectionString(databaseName As String) As String
        Dim b As New SqlConnectionStringBuilder With {
            .DataSource = _server, .InitialCatalog = databaseName, .IntegratedSecurity = True, .ConnectTimeout = 5}
        Return b.ConnectionString
    End Function

    Private Function Scalar(sql As String) As Integer
        Using c As New SqlConnection(ConnectionString(Database))
            c.Open()
            Using cmd As New SqlCommand(sql, c)
                Return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture)
            End Using
        End Using
    End Function

    Private Sub CreateDatabase(masterConnection As String, scriptPath As String)
        Execute(masterConnection,
                "IF DB_ID('" & Database & "') IS NOT NULL BEGIN ALTER DATABASE [" & Database & "] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [" & Database & "]; END; " &
                "CREATE DATABASE [" & Database & "] COLLATE Latin1_General_CI_AS;")
        Dim batch As New StringBuilder()
        For Each line In File.ReadAllLines(scriptPath)
            If line.Trim().Equals("GO", StringComparison.OrdinalIgnoreCase) Then
                Execute(ConnectionString(Database), batch.ToString())
                batch.Clear()
            Else
                batch.AppendLine(line)
            End If
        Next
        If batch.ToString().Trim().Length > 0 Then Execute(ConnectionString(Database), batch.ToString())
    End Sub

    Private Sub Execute(connectionString As String, sql As String)
        Using c As New SqlConnection(connectionString)
            c.Open()
            Using cmd As New SqlCommand(sql, c)
                cmd.ExecuteNonQuery()
            End Using
        End Using
    End Sub

    Private Sub Check(condition As Boolean, what As String)
        If condition Then
            Console.WriteLine("  ok   " & what)
        Else
            Console.WriteLine("  FAIL " & what)
            _failures += 1
        End If
    End Sub
End Module
