using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace SimpleReports.CrystalBridge
{
    /// <summary>An image on a page of a Crystal PDF export; lengths in pt from the top left of the page.</summary>
    public sealed class PlacedImage
    {
        public PlacedImage(int page, double x, double y, double width, double height, byte[] bytes, string extension)
        {
            Page = page;
            X = x;
            Y = y;
            Width = width;
            Height = height;
            Bytes = bytes;
            Extension = extension;
        }

        public int Page { get; }
        public double X { get; }
        public double Y { get; }
        public double Width { get; }
        public double Height { get; }
        public byte[] Bytes { get; }

        /// <summary>.png or .jpg.</summary>
        public string Extension { get; }
    }

    /// <summary>A picture object of a report.</summary>
    public sealed class PictureSlot
    {
        public PictureSlot(string key, double x, double width, double height)
        {
            Key = key;
            X = x;
            Width = width;
            Height = height;
        }

        /// <summary>"part/object", as in <see cref="ConversionOptions.Pictures"/>.</summary>
        public string Key { get; }

        /// <summary>Left edge on the page.</summary>
        public double X { get; }

        public double Width { get; }
        public double Height { get; }
    }

    /// <summary>
    /// Finds the picture objects of a report in a Crystal PDF export (K15: no RAS interface returns the picture bytes).
    /// </summary>
    public static class PictureMatcher
    {
        private const double Tolerance = 1.5;

        /// <summary>The picture objects of a dump in print order, with their place on the page.</summary>
        public static IReadOnlyList<PictureSlot> Slots(ReportDump dump)
        {
            var slots = new List<PictureSlot>();
            Add(slots, dump, dump.Main, dump.PrintOptions.Child("PageMargins").Int("Left") / 20.0);
            return slots;
        }

        private static void Add(List<PictureSlot> slots, ReportDump dump, ReportPart part, double left)
        {
            // the page footer is the last thing on a page, also after the report footer
            foreach (XElement area in part.ReportDefinition.All("Area").OrderBy(a => a.Enum("AreaPairType") == "Page" && a.Enum("AreaType") == "Footer" ? 1 : 0))
                foreach (XElement o in area.All("ReportObject"))
                {
                    double x = left + o.Int("Left") / 20.0;
                    if (o.Kind() == "PictureObject") slots.Add(new PictureSlot(part.Id + "/" + o.Text("ObjectName"), x, o.Int("Width") / 20.0, o.Int("Height") / 20.0));
                    else if (o.Kind() == "SubreportObject")
                    {
                        ReportPart? sub = dump.Subreports.FirstOrDefault(s => string.Equals(s.Name, o.Text("SubreportName"), StringComparison.OrdinalIgnoreCase));
                        if (sub != null && part == dump.Main) Add(slots, dump, sub, x);
                    }
                }
        }

        /// <summary>The image of each slot, by key; slots without an image are missing.</summary>
        public static IReadOnlyDictionary<string, PlacedImage> Match(IReadOnlyList<PictureSlot> slots, IEnumerable<PlacedImage> images)
        {
            var result = new Dictionary<string, PlacedImage>(StringComparer.Ordinal);
            List<PlacedImage> free = images.OrderBy(i => i.Page).ThenBy(i => i.Y).ThenBy(i => i.X).ToList();
            foreach (PictureSlot slot in slots)
            {
                PlacedImage? image = free.FirstOrDefault(i => Near(i.X, slot.X) && Near(i.Width, slot.Width) && Near(i.Height, slot.Height))
                    ?? free.FirstOrDefault(i => Near(i.Width, slot.Width) && Near(i.Height, slot.Height));
                if (image == null || result.ContainsKey(slot.Key)) continue;
                result.Add(slot.Key, image);
                free.Remove(image);
            }
            return result;
        }

        private static bool Near(double a, double b) => Math.Abs(a - b) <= Tolerance;
    }
}
