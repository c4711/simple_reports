using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace SimpleReports.PageModel
{
    /// <summary>
    /// Writes the Page Model as JSON (Appendix A), the dev/test "layout dump". Deterministic:
    /// fixed property order, numbers rounded to 0.01 and formatted through decimal (AD29).
    /// </summary>
    public static class PageModelJsonWriter
    {
        public static string Write(PageModelDocument document)
        {
            var w = new StringBuilder();
            w.Append("{\n");
            w.Append("  \"pageModelVersion\": ").Append(Str(document.Version)).Append(",\n");
            w.Append("  \"report\": ").Append(Str(document.Report)).Append(",\n");
            w.Append("  \"fonts\": [");
            for (int i = 0; i < document.Fonts.Count; i++)
            {
                FontEntry f = document.Fonts[i];
                w.Append(i == 0 ? "\n" : ",\n");
                w.Append("    { \"id\": ").Append(Str(f.Id))
                    .Append(", \"family\": ").Append(Str(f.Family))
                    .Append(", \"bold\": ").Append(Bool(f.Bold))
                    .Append(", \"italic\": ").Append(Bool(f.Italic))
                    .Append(", \"file\": ").Append(Str(Path.GetFileName(f.Path)));
                if (f.Index != 0) w.Append(", \"index\": ").Append(f.Index.ToString(CultureInfo.InvariantCulture));
                w.Append(", \"hash\": ").Append(Str(f.Hash)).Append(" }");
            }
            w.Append(document.Fonts.Count == 0 ? "],\n" : "\n  ],\n");
            if (document.Images.Count > 0)
            {
                w.Append("  \"images\": [");
                for (int i = 0; i < document.Images.Count; i++)
                {
                    ImageEntry m = document.Images[i];
                    w.Append(i == 0 ? "\n" : ",\n");
                    w.Append("    { \"id\": ").Append(Str(m.Id))
                        .Append(", \"source\": ").Append(Str(Path.GetFileName(m.Path)))
                        .Append(", \"hash\": ").Append(Str(m.Hash))
                        .Append(", \"pixelWidth\": ").Append(m.PixelWidth.ToString(CultureInfo.InvariantCulture))
                        .Append(", \"pixelHeight\": ").Append(m.PixelHeight.ToString(CultureInfo.InvariantCulture)).Append(" }");
                }
                w.Append("\n  ],\n");
            }
            w.Append("  \"pages\": [");
            for (int p = 0; p < document.Pages.Count; p++)
            {
                Page page = document.Pages[p];
                w.Append(p == 0 ? "\n" : ",\n");
                w.Append("    {\n");
                w.Append("      \"number\": ").Append(page.Number.ToString(CultureInfo.InvariantCulture))
                    .Append(", \"logicalNumber\": ").Append(page.LogicalNumber.ToString(CultureInfo.InvariantCulture))
                    .Append(", \"width\": ").Append(Num(page.Width))
                    .Append(", \"height\": ").Append(Num(page.Height))
                    .Append(", \"orientation\": ").Append(Str(page.Landscape ? "landscape" : "portrait")).Append(",\n");
                w.Append("      \"items\": [");
                for (int i = 0; i < page.Items.Count; i++)
                {
                    w.Append(i == 0 ? "\n        " : ",\n        ");
                    WriteItem(w, page.Items[i]);
                }
                w.Append(page.Items.Count == 0 ? "]\n" : "\n      ]\n");
                w.Append("    }");
            }
            w.Append(document.Pages.Count == 0 ? "]\n" : "\n  ]\n");
            w.Append("}\n");
            return w.ToString();
        }

        private static void WriteItem(StringBuilder w, PageItem item)
        {
            switch (item)
            {
                case TextItem t:
                    w.Append("{ \"kind\": \"text\", \"x\": ").Append(Num(t.X))
                        .Append(", \"baseline\": ").Append(Num(t.Baseline))
                        .Append(", \"font\": ").Append(Str(t.Font))
                        .Append(", \"size\": ").Append(Num(t.Size))
                        .Append(", \"color\": ").Append(Str(t.Color))
                        .Append(", \"text\": ").Append(Str(t.Text))
                        .Append(", \"width\": ").Append(Num(t.Width));
                    if (t.Underline) w.Append(", \"underline\": true");
                    if (t.Strike) w.Append(", \"strike\": true");
                    if (t.Clip != null) Clip(w, t.Clip);
                    break;
                case RectItem r:
                    w.Append("{ \"kind\": \"rect\", \"x\": ").Append(Num(r.X))
                        .Append(", \"y\": ").Append(Num(r.Y))
                        .Append(", \"w\": ").Append(Num(r.W))
                        .Append(", \"h\": ").Append(Num(r.H));
                    if (r.Stroke != null)
                    {
                        w.Append(", \"stroke\": ").Append(Str(r.Stroke)).Append(", \"strokeWidth\": ").Append(Num(r.StrokeWidth));
                        if (r.StrokeStyle != "solid") w.Append(", \"strokeStyle\": ").Append(Str(r.StrokeStyle));
                    }
                    if (r.Fill != null) w.Append(", \"fill\": ").Append(Str(r.Fill));
                    if (r.Radius > 0) w.Append(", \"radius\": ").Append(Num(r.Radius));
                    break;
                case ImageItem m:
                    w.Append("{ \"kind\": \"image\", \"x\": ").Append(Num(m.X))
                        .Append(", \"y\": ").Append(Num(m.Y))
                        .Append(", \"w\": ").Append(Num(m.W))
                        .Append(", \"h\": ").Append(Num(m.H))
                        .Append(", \"image\": ").Append(Str(m.Image))
                        .Append(", \"fit\": ").Append(Str(m.Fit));
                    if (m.Clip != null) Clip(w, m.Clip);
                    break;
                case LineItem l:
                    w.Append("{ \"kind\": \"line\", \"x1\": ").Append(Num(l.X1))
                        .Append(", \"y1\": ").Append(Num(l.Y1))
                        .Append(", \"x2\": ").Append(Num(l.X2))
                        .Append(", \"y2\": ").Append(Num(l.Y2))
                        .Append(", \"width\": ").Append(Num(l.Width))
                        .Append(", \"color\": ").Append(Str(l.Color))
                        .Append(", \"style\": ").Append(Str(l.Style));
                    break;
                default:
                    throw new InvalidOperationException("Unknown page item " + item.GetType().Name);
            }
            if (item.Source != null) w.Append(", \"src\": ").Append(Str(item.Source));
            w.Append(" }");
        }

        private static void Clip(StringBuilder w, Rect clip) =>
            w.Append(", \"clip\": [").Append(Num(clip.X)).Append(", ").Append(Num(clip.Y)).Append(", ")
                .Append(Num(clip.W)).Append(", ").Append(Num(clip.H)).Append(']');

        private static string Num(double value) =>
            Math.Round((decimal)value, 2, MidpointRounding.AwayFromZero).ToString("0.##", CultureInfo.InvariantCulture);

        private static string Bool(bool value) => value ? "true" : "false";

        private static string Str(string value)
        {
            var sb = new StringBuilder(value.Length + 2);
            sb.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }
    }
}
