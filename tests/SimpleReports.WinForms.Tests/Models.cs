using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using SimpleReports.PageModel;
using SimpleReports.Tests;

namespace SimpleReports.WinForms.Tests
{
    /// <summary>Small hand-made Page Models and helpers for the renderer tests.</summary>
    internal static class Models
    {
        public static string Hash(string path)
        {
            using (SHA256 sha = SHA256.Create())
                return "sha256:" + BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
        }

        public static FontEntry Font(string id, string family, string path) => new FontEntry(id, family, false, false, path, Hash(path));

        public static FontEntry LiberationSans(string id = "f1") => Font(id, "Liberation Sans", Path.Combine(TestPaths.Fonts, "LiberationSans-Regular.ttf"));

        /// <summary>One A4 page with the given items.</summary>
        public static PageModelDocument OnePage(IReadOnlyList<FontEntry> fonts, params PageItem[] items) =>
            new PageModelDocument("test", fonts, new[] { new Page(1, 1, 595.28, 841.89, false, items) });

        public static TextItem Text(string font, double x, double baseline, double size, string text, double width) =>
            new TextItem(x, baseline, font, size, "#000000", text, width, false, null, null);

        /// <summary>Runs <paramref name="action"/> on an STA thread, as WinForms dialogs need.</summary>
        public static void OnSta(Action action)
        {
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    error = ex;
                }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        }
    }
}
