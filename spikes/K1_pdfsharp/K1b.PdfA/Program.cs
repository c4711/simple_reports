// Throw-away prototype for check K1b: can PDFsharp 6.2.4 (MIT) produce a valid PDF/A-3b file with an
// embedded factur-x.xml (ZUGFeRD / Factur-X container), without workarounds in PDFsharp's internals?
//
// Usage: K1b.PdfA <variant> <out.pdf> <fontDir> <iccFile> <invoice.xml>
//   variant: plain   – ordinary PDF, AddEmbeddedFile only
//            setpdfa – plain + PDFsharp's own doc.SetPdfA()
//            full    – our own XMP, output intent, /AF and AFRelationship through PDFsharp's object API
using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;

static class Program
{
    const string Date = "D:20260101000000Z";
    const string XmpDate = "2026-01-01T00:00:00Z";
    const string Title = "Rechnung 4711";
    const string Creator = "SimpleReports K1b";

    static int Main(string[] a)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        string variant = a[0], outPath = a[1], fontDir = a[2], icc = a[3], xml = a[4];

        GlobalFontSettings.FontResolver = new HashFontResolver();
        var doc = new PdfDocument();
        doc.Info.Title = Title;
        doc.Info.Creator = Creator;
        doc.Info.Elements.SetString("/CreationDate", Date);
        doc.Info.Elements.SetString("/ModDate", Date);
        doc.Internals.FirstDocumentID = "00112233445566778899AABBCCDDEEFF";
        doc.Internals.SecondDocumentID = "00112233445566778899AABBCCDDEEFF";
        if (variant == "setpdfa") doc.SetPdfA();

        // page content: text, line, box
        var page = doc.AddPage();
        page.Width = XUnit.FromPoint(595.28);
        page.Height = XUnit.FromPoint(841.89);
        using (var g = XGraphics.FromPdfPage(page))
        {
            var f = new XFont(HashFontResolver.Register(File.ReadAllBytes(Path.Combine(fontDir, "LiberationSans-Regular.ttf"))),
                              10, XFontStyleEx.Regular, new XPdfFontOptions(PdfFontEncoding.Unicode));
            var fb = new XFont(HashFontResolver.Register(File.ReadAllBytes(Path.Combine(fontDir, "LiberationSans-Bold.ttf"))),
                               14, XFontStyleEx.Regular, new XPdfFontOptions(PdfFontEncoding.Unicode));
            g.DrawString("Rechnung 4711", fb, XBrushes.Black, 56, 80, XStringFormats.BaseLineLeft);
            g.DrawString("Summe netto 1.000,00 €   USt 19 % 190,00 €   Gesamt 1.190,00 €", f, XBrushes.Black, 56, 110, XStringFormats.BaseLineLeft);
            g.DrawLine(new XPen(XColors.Black, 0.5), 56, 120, 540, 120);
            g.DrawRectangle(new XPen(XColors.Black, 0.5), 56, 130, 484, 40);
        }

        // embedded invoice XML (PDFsharp API)
        byte[] xmlBytes = File.ReadAllBytes(xml);
        doc.AddEmbeddedFile("factur-x.xml", new MemoryStream(xmlBytes));

        if (variant == "full")
        {
            var catalog = doc.Internals.Catalog;

            // 1. file specification: AFRelationship, description, MIME subtype, params; catalog /AF
            var names = catalog.Elements.GetDictionary("/Names").Elements.GetDictionary("/EmbeddedFiles").Elements.GetArray("/Names");
            var fileSpecRef = (PdfReference)names.Elements[1];
            var fileSpec = (PdfDictionary)fileSpecRef.Value;
            fileSpec.Elements.SetName("/AFRelationship", "/Alternative");
            fileSpec.Elements.SetString("/Desc", "Factur-X/ZUGFeRD invoice");
            fileSpec.Elements.SetString("/UF", "factur-x.xml");
            fileSpec.Elements.SetString("/F", "factur-x.xml");
            var ef = fileSpec.Elements.GetDictionary("/EF");
            var efStream = (PdfDictionary)((PdfReference)ef.Elements["/F"]).Value;
            efStream.Elements.SetName("/Subtype", "/text/xml");
            var prms = new PdfDictionary(doc);
            prms.Elements.SetString("/ModDate", Date);
            prms.Elements.SetInteger("/Size", xmlBytes.Length);
            efStream.Elements["/Params"] = prms;
            var af = new PdfArray(doc);
            af.Elements.Add(fileSpecRef);
            catalog.Elements["/AF"] = af;

            // 2. output intent with sRGB ICC profile
            var iccStream = new PdfDictionary(doc);
            iccStream.Elements.SetInteger("/N", 3);
            iccStream.CreateStream(File.ReadAllBytes(icc));
            doc.Internals.AddObject(iccStream);
            var oi = new PdfDictionary(doc);
            oi.Elements.SetName("/Type", "/OutputIntent");
            oi.Elements.SetName("/S", "/GTS_PDFA1");
            oi.Elements.SetString("/OutputConditionIdentifier", "sRGB IEC61966-2.1");
            oi.Elements.SetString("/Info", "sRGB IEC61966-2.1");
            oi.Elements.SetReference("/DestOutputProfile", iccStream);
            var ois = new PdfArray(doc);
            ois.Elements.Add(oi);
            catalog.Elements["/OutputIntents"] = ois;

            // 3. our own XMP (PDF/A-3b + Factur-X extension schema)
            var meta = new PdfDictionary(doc);
            meta.Elements.SetName("/Type", "/Metadata");
            meta.Elements.SetName("/Subtype", "/XML");
            meta.CreateStream(Encoding.UTF8.GetBytes(Xmp()));
            doc.Internals.AddObject(meta);
            catalog.Elements.SetReference("/Metadata", meta);
        }

        byte[] bytes;
        using (var ms = new MemoryStream()) { doc.Save(ms, false); bytes = ms.ToArray(); }
        File.WriteAllBytes(outPath, bytes);
        if (variant == "full") File.WriteAllText(outPath + ".xmp", Xmp(), new UTF8Encoding(false));
        Console.WriteLine($"{variant}: {outPath} ({bytes.Length} bytes), producer in Info: {doc.Info.Producer}");
        return 0;
    }

    static string Xmp() =>
"<?xpacket begin=\"﻿\" id=\"W5M0MpCehiHzreSzNTczkc9d\"?>\n" +
"<x:xmpmeta xmlns:x=\"adobe:ns:meta/\">\n" +
" <rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">\n" +
"  <rdf:Description rdf:about=\"\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\">\n" +
"   <pdfaid:part>3</pdfaid:part>\n" +
"   <pdfaid:conformance>B</pdfaid:conformance>\n" +
"  </rdf:Description>\n" +
"  <rdf:Description rdf:about=\"\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\">\n" +
"   <dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">" + Title + "</rdf:li></rdf:Alt></dc:title>\n" +
"  </rdf:Description>\n" +
"  <rdf:Description rdf:about=\"\" xmlns:pdf=\"http://ns.adobe.com/pdf/1.3/\">\n" +
"   <pdf:Producer>PDFsharp 6.2.4</pdf:Producer>\n" +
"  </rdf:Description>\n" +
"  <rdf:Description rdf:about=\"\" xmlns:xmp=\"http://ns.adobe.com/xap/1.0/\">\n" +
"   <xmp:CreatorTool>" + Creator + "</xmp:CreatorTool>\n" +
"   <xmp:CreateDate>" + XmpDate + "</xmp:CreateDate>\n" +
"   <xmp:ModifyDate>" + XmpDate + "</xmp:ModifyDate>\n" +
"  </rdf:Description>\n" +
"  <rdf:Description rdf:about=\"\" xmlns:fx=\"urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#\">\n" +
"   <fx:DocumentType>INVOICE</fx:DocumentType>\n" +
"   <fx:DocumentFileName>factur-x.xml</fx:DocumentFileName>\n" +
"   <fx:Version>1.0</fx:Version>\n" +
"   <fx:ConformanceLevel>EN 16931</fx:ConformanceLevel>\n" +
"  </rdf:Description>\n" +
"  <rdf:Description rdf:about=\"\" xmlns:pdfaExtension=\"http://www.aiim.org/pdfa/ns/extension/\"\n" +
"     xmlns:pdfaSchema=\"http://www.aiim.org/pdfa/ns/schema#\" xmlns:pdfaProperty=\"http://www.aiim.org/pdfa/ns/property#\">\n" +
"   <pdfaExtension:schemas><rdf:Bag><rdf:li rdf:parseType=\"Resource\">\n" +
"    <pdfaSchema:schema>Factur-X PDFA Extension Schema</pdfaSchema:schema>\n" +
"    <pdfaSchema:namespaceURI>urn:factur-x:pdfa:CrossIndustryDocument:invoice:1p0#</pdfaSchema:namespaceURI>\n" +
"    <pdfaSchema:prefix>fx</pdfaSchema:prefix>\n" +
"    <pdfaSchema:property><rdf:Seq>\n" +
Prop("DocumentFileName", "The name of the embedded XML document") +
Prop("DocumentType", "The type of the hybrid document in capital letters, e.g. INVOICE or ORDER") +
Prop("Version", "The actual version of the standard applying to the embedded XML document") +
Prop("ConformanceLevel", "The conformance level of the embedded XML document") +
"    </rdf:Seq></pdfaSchema:property>\n" +
"   </rdf:li></rdf:Bag></pdfaExtension:schemas>\n" +
"  </rdf:Description>\n" +
" </rdf:RDF>\n" +
"</x:xmpmeta>\n" +
"<?xpacket end=\"w\"?>";

    static string Prop(string name, string desc) =>
"     <rdf:li rdf:parseType=\"Resource\"><pdfaProperty:name>" + name + "</pdfaProperty:name>" +
"<pdfaProperty:valueType>Text</pdfaProperty:valueType><pdfaProperty:category>external</pdfaProperty:category>" +
"<pdfaProperty:description>" + desc + "</pdfaProperty:description></rdf:li>\n";

    sealed class HashFontResolver : IFontResolver
    {
        static readonly ConcurrentDictionary<string, byte[]> Fonts = new ConcurrentDictionary<string, byte[]>();
        public static string Register(byte[] data)
        {
            string key;
            using (var sha = SHA256.Create()) key = "h" + BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").Substring(0, 32).ToLowerInvariant();
            Fonts.TryAdd(key, data);
            return key;
        }
        public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic)
            => Fonts.ContainsKey(familyName) ? new FontResolverInfo(familyName) : null;
        public byte[] GetFont(string faceName) => Fonts[faceName];
    }
}
