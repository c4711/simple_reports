using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using CrystalDecisions.ReportAppServer.ClientDoc;
using CrystalDecisions.ReportAppServer.Controllers;
using CrystalDecisions.ReportAppServer.DataDefModel;
using CrystalDecisions.ReportAppServer.ReportDefModel;
using CrystalDecisions.Shared;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using DataSet = System.Data.DataSet;
using ReportDocument = CrystalDecisions.CrystalReports.Engine.ReportDocument;

namespace SimpleReports.CrystalBridge
{
    /// <summary>
    /// Gets the static pictures of a report (K15): a Crystal PDF export embeds each picture at its original pixel size. The
    /// export needs no database: the report runs on one made-up row per table, with the sections that hold pictures.
    /// </summary>
    internal static class PictureExport
    {
        /// <summary>Writes the pictures next to the report; returns the file names by "part/object".</summary>
        public static Dictionary<string, string> Write(string rpt, ReportDump dump, string folder, string name)
        {
            var files = new Dictionary<string, string>(StringComparer.Ordinal);
            IReadOnlyList<PictureSlot> slots = PictureMatcher.Slots(dump);
            if (slots.Count == 0) return files;
            foreach (KeyValuePair<string, PlacedImage> m in PictureMatcher.Match(slots, Export(rpt)))
            {
                string part = m.Key.Substring(0, m.Key.IndexOf('/')), obj = m.Key.Substring(m.Key.IndexOf('/') + 1);
                string file = name + "_" + (part == "main" ? "" : part + "_") + obj + m.Value.Extension;
                foreach (char c in Path.GetInvalidFileNameChars()) file = file.Replace(c, '_');
                File.WriteAllBytes(Path.Combine(folder, file), m.Value.Bytes);
                files.Add(m.Key, file);
            }
            return files;
        }

        private static List<PlacedImage> Export(string rpt)
        {
            string pdf = Path.Combine(Path.GetTempPath(), "crystalbridge_" + Guid.NewGuid().ToString("N") + ".pdf"), rptCopy = Path.ChangeExtension(pdf, ".rpt");
            var doc = new ReportDocument();
            try
            {
                doc.Load(rpt, OpenReportMethod.OpenReportByTempCopy);
                ISCDReportClientDocument rcd = doc.ReportClientDocument;
                OnlyPictures(rcd.ReportDefController, HasPictures(rcd));
                Unlink(rcd.DatabaseController);
                foreach (string name in rcd.SubreportController.GetSubreportNames().Cast<string>().ToList()) Unlink(rcd.SubreportController.GetSubreport(name).DatabaseController);
                doc.SaveAs(rptCopy);
                CrystalDump.Close(doc);
                doc = new ReportDocument();
                doc.Load(rptCopy);
                rcd = doc.ReportClientDocument;
                CrystalReport.Bind(doc, Dummy(rcd.DatabaseController.Database));
                foreach (ReportDocument sub in doc.Subreports) CrystalReport.Bind(sub, Dummy(rcd.SubreportController.GetSubreport(sub.Name).DatabaseController.Database));
                doc.RecordSelectionFormula = "";
                CrystalReport.SetDummyParameters(doc);
                doc.ExportToDisk(ExportFormatType.PortableDocFormat, pdf);
                return Images(pdf);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("  no pictures: " + CrystalReport.OneLine(ex.Message));
                return new List<PlacedImage>();
            }
            finally
            {
                CrystalDump.Close(doc);
                if (File.Exists(pdf)) File.Delete(pdf);
                if (File.Exists(rptCopy)) File.Delete(rptCopy);
            }
        }

        /// <summary>Without links every table gives its row; Crystal cannot join DataSet tables on some field types.</summary>
        private static void Unlink(DatabaseController controller)
        {
            foreach (ISCRTableLink link in controller.Database.TableLinks.Cast<ISCRTableLink>().ToList()) controller.RemoveTableLink((TableLink)link);
        }

        private static HashSet<string> HasPictures(ISCDReportClientDocument rcd)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string name in rcd.SubreportController.GetSubreportNames().Cast<string>().ToList())
            {
                var sub = rcd.SubreportController.GetSubreport(name);
                if (OnlyPictures(sub.ReportDefController, new HashSet<string>())) result.Add(name);
            }
            return result;
        }

        /// <summary>Shows every section that has a picture, and only those; true when there is one.</summary>
        private static bool OnlyPictures(ReportDefController2 controller, ISet<string> subreports)
        {
            bool any = false;
            foreach (Area area in controller.ReportDefinition.Areas)
            {
                foreach (Section section in area.Sections)
                {
                    bool keep = false;
                    foreach (ISCRReportObject o in section.ReportObjects.Cast<ISCRReportObject>().ToList())
                    {
                        bool wanted = o.Kind == CrReportObjectKindEnum.crReportObjectKindPicture
                            || (o.Kind == CrReportObjectKindEnum.crReportObjectKindSubreport && subreports.Contains(((ISCRSubreportObject)o).SubreportName));
                        if (!wanted) continue;   // removing the other objects through RAS corrupts the runtime's memory
                        keep = true;
                        ISCRReportObject shown = o.Clone(true);
                        shown.Format.EnableSuppress = false;
                        Clear(shown.Format.ConditionFormulas, (int)CrObjectFormatConditionFormulaTypeEnum.crObjectFormatConditionFormulaTypeEnableSuppress);
                        controller.ReportObjectController.Modify(o, shown);
                    }
                    any |= keep;
                    var format = (SectionFormat)section.Format.Clone(true);
                    format.EnableSuppress = !keep;
                    format.EnableSuppressIfBlank = false;
                    Clear(format.ConditionFormulas, (int)CrSectionAreaFormatConditionFormulaTypeEnum.crSectionAreaConditionFormulaTypeEnableSuppress);
                    controller.ReportSectionController.SetProperty(section, CrReportSectionPropertyEnum.crReportSectionPropertyFormat, format);
                }
                var areaFormat = (AreaFormat)area.Format.Clone(true);
                areaFormat.EnableSuppress = false;
                areaFormat.EnableHideForDrillDown = false;
                Clear(areaFormat.ConditionFormulas, (int)CrSectionAreaFormatConditionFormulaTypeEnum.crSectionAreaConditionFormulaTypeEnableSuppress);
                controller.ReportAreaController.SetProperty(area, CrReportAreaPropertyEnum.crReportAreaPropertyFormat, areaFormat);
            }
            return any;
        }

        private static void Clear(dynamic formulas, int slot)
        {
            dynamic formula = formulas[slot];
            if (formula != null) formula.Text = "";
        }

        /// <summary>One row per table; equal values, as a subreport link expects.</summary>
        private static DataSet Dummy(CrystalDecisions.ReportAppServer.DataDefModel.Database database)
        {
            var set = new DataSet("Pictures");
            foreach (ISCRTable t in database.Tables)
            {
                var table = new DataTable(t.Alias);
                var values = new List<object>();
                foreach (ISCRField f in t.DataFields)
                {
                    object value = Value(f.Type);
                    table.Columns.Add(f.Name, value.GetType());
                    values.Add(value);
                }
                table.Rows.Add(values.ToArray());
                set.Tables.Add(table);
            }
            return set;
        }

        private static object Value(CrFieldValueTypeEnum type)
        {
            switch (type)
            {
                case CrFieldValueTypeEnum.crFieldValueTypeStringField:
                case CrFieldValueTypeEnum.crFieldValueTypePersistentMemoField:
                case CrFieldValueTypeEnum.crFieldValueTypeTransientMemoField: return "1";
                case CrFieldValueTypeEnum.crFieldValueTypeBooleanField: return true;
                case CrFieldValueTypeEnum.crFieldValueTypeDateField:
                case CrFieldValueTypeEnum.crFieldValueTypeTimeField:
                case CrFieldValueTypeEnum.crFieldValueTypeDateTimeField: return new DateTime(2000, 1, 1);
                case CrFieldValueTypeEnum.crFieldValueTypeBlobField: return new byte[] { 0 };
                default: return 1.0;   // one type for all numbers: Crystal does not join different ones
            }
        }

        private static List<PlacedImage> Images(string pdf)
        {
            var result = new List<PlacedImage>();
            using (PdfDocument doc = PdfDocument.Open(pdf))
                foreach (Page page in doc.GetPages())
                    foreach (IPdfImage image in page.GetImages())
                    {
                        byte[] bytes;
                        string extension = ".png";
                        if (!image.TryGetPng(out bytes))
                        {
                            bytes = image.RawBytes.ToArray();
                            extension = ".jpg";
                            if (bytes.Length < 2 || bytes[0] != 0xFF || bytes[1] != 0xD8) continue;
                        }
                        result.Add(new PlacedImage(page.Number, image.BoundingBox.Left, page.Height - image.BoundingBox.Top, image.BoundingBox.Width, image.BoundingBox.Height, bytes, extension));
                    }
            return result;
        }
    }
}
