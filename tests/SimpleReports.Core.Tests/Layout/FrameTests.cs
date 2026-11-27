using System.Collections.Generic;
using System.Linq;
using SimpleReports.Data;
using SimpleReports.PageModel;
using Xunit;
using static SimpleReports.Core.Tests.Layout.LayoutKit;

namespace SimpleReports.Core.Tests.Layout
{
    /// <summary>
    /// WP12, T-CLI-04: the element and section frames <c>sr render --overlay</c> draws (<see cref="Page.Frames"/>) are the
    /// boxes as laid out: an element's design box moved to where its section printed, one frame per page for a growing
    /// element or a section split across pages, subreport sections inside the subreport's box.
    /// </summary>
    public sealed class FrameTests
    {
        // The frame of LayoutKit: Letter (612 × 792 pt), 18 pt margins; report header 29.25, page header 30, page footer 30.
        private const double Left = 18, BodyWidth = 612 - 36;

        private static ElementFrame Single(Page page, string source) => page.Frames.Single(f => f.Source == source);

        [Fact]
        public void AFixedElementHasItsDesignBoxWhereItsSectionPrinted()
        {
            string body = Section("Details", "D", 400, Field("Amount", "{T.txt}", 1000, 60, 3000, 240));
            PageModelDocument model = Render(Frame("frames", body), Table(3), frames: true).PageModel!;
            Page page = model.Pages[0];

            // Sections: report header, page header, then the three details instances, each 20 pt.
            List<ElementFrame> details = page.Frames.Where(f => f.Source == "section:D").ToList();
            Assert.Equal(3, details.Count);
            Assert.All(details, f => Assert.Equal((Left, BodyWidth, 20.0), (f.X, f.W, f.H)));
            Assert.Equal(new[] { 18 + 29.25 + 30, 18 + 29.25 + 30 + 20, 18 + 29.25 + 30 + 40 }, details.Select(f => f.Y));

            List<ElementFrame> amounts = page.Frames.Where(f => f.Source == "section:D/elem:Amount").ToList();
            Assert.Equal(3, amounts.Count);
            for (int i = 0; i < 3; i++)
                Assert.Equal((Left + 50, details[i].Y + 3, 150.0, 12.0), (amounts[i].X, amounts[i].Y, amounts[i].W, amounts[i].H));
            Assert.False(amounts[0].IsSection);
            Assert.True(details[0].IsSection);
        }

        [Fact]
        public void AGrowingElementSplitAcrossPagesHasAFramePerPage()
        {
            string body = Spacer(12000) + Section("Details", "D", 300, Text("Long", 0, 0, 4320, 240, Lines("A", 40), grow: true));
            PageModelDocument model = Render(Frame("frames", body), Table(1), frames: true).PageModel!;

            List<(int Page, ElementFrame Frame)> parts = model.Pages.SelectMany(p => p.Frames.Where(f => f.Source == "section:D/elem:Long").Select(f => (p.Number, f))).ToList();
            Assert.True(parts.Count >= 2, "The text should continue on the next page.");
            Assert.Equal(parts.Count, parts.Select(p => p.Page).Distinct().Count());
            foreach (var (number, frame) in parts)
            {
                // Every line of the element on that page lies inside its frame.
                Page page = model.Pages[number - 1];
                foreach (TextItem t in page.Items.OfType<TextItem>().Where(t => t.Source == "section:D/elem:Long"))
                    Assert.True(t.Baseline > frame.Y && t.Baseline < frame.Y + frame.H, t.Text + " is outside its frame on page " + number);
                Assert.Equal((Left, 216.0), (frame.X, frame.W));
            }
        }

        [Fact]
        public void SubreportSectionsLieInsideTheSubreportsBox()
        {
            string sub = "<Subreport name=\"Sub1\" x=\"252\" y=\"0\" w=\"216\" h=\"15\">" + LayoutKit.Data
                + "<Sections>" + Section("Details", "SD", 240, Field("S", "{T.txt}", 0, 0, 4320, 240)) + "</Sections></Subreport>";
            string body = Section("Details", "D", 400, sub);
            PageModelDocument model = Render(Frame("frames", body), Table(1), new Dictionary<string, RowSet> { ["Sub1"] = Table(3, "S") }, frames: true).PageModel!;
            Page page = model.Pages[0];

            ElementFrame box = Single(page, "section:D/elem:Sub1");
            Assert.Equal((Left + 252, 216.0, 36.0), (box.X, box.W, box.H));
            List<ElementFrame> rows = page.Frames.Where(f => f.Source == "subreport:Sub1/section:SD").ToList();
            Assert.Equal(3, rows.Count);
            Assert.All(rows, r => Assert.Equal((box.X, 216.0, 12.0), (r.X, r.W, r.H)));
            Assert.Equal(box.Y, rows[0].Y);
            Assert.Equal(3, page.Frames.Count(f => f.Source == "subreport:Sub1/section:SD/elem:S"));
        }

        [Fact]
        public void WithoutTheRequestThereAreNoFrames()
        {
            string body = Section("Details", "D", 400, Field("Amount", "{T.txt}", 1000, 60, 3000, 240));
            PageModelDocument model = Render(Frame("frames", body), Table(3)).PageModel!;
            Assert.All(model.Pages, p => Assert.Empty(p.Frames));
        }
    }
}
