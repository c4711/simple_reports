using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace SimpleReports.Cli
{
    /// <summary>
    /// <c>sr samples</c> (T-CLI-05 finding 11): the feature samples of the repository, embedded, so that an agent or author who
    /// only has <c>sr</c> can read and render them. Files of the user are never overwritten.
    /// </summary>
    internal static class SamplesCommand
    {
        private const string Prefix = "SimpleReports.Cli.samples/";

        public static int Run(string[] args, TextWriter output)
        {
            string folder = "samples";
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--out") folder = Program.Value(args, ref i);
                else if (args[i] == "--help")
                {
                    output.Write(Program.Usage);
                    return Program.ExitOk;
                }
                else throw new UsageException("Unknown argument '" + args[i] + "' for samples.");
            }
            folder = Path.GetFullPath(folder);

            Assembly assembly = typeof(SamplesCommand).Assembly;
            List<string> names = assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal).ToList();
            int written = 0, failed = 0;
            foreach (string name in names)
            {
                string relative = name.Substring(Prefix.Length);
                string path = Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));
                try
                {
                    byte[] content = Read(assembly, name);
                    if (File.Exists(path))
                    {
                        if (File.ReadAllBytes(path).AsSpan().SequenceEqual(content)) continue;
                        output.WriteLine("Kept " + path + ": it is there with other content.");
                        failed++;
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.WriteAllBytes(path, content);
                    written++;
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException || ex is ArgumentException)
                {
                    output.WriteLine("Cannot write " + path + ": " + ex.Message);
                    failed++;
                }
            }
            output.WriteLine("Wrote " + written + " of " + names.Count + " files to " + folder + (failed == 0 ? ". Start with README.md." : "."));
            return failed == 0 ? Program.ExitOk : Program.ExitReportErrors;
        }

        private static byte[] Read(Assembly assembly, string name)
        {
            using (Stream stream = assembly.GetManifestResourceStream(name)!)
            using (var buffer = new MemoryStream())
            {
                stream.CopyTo(buffer);
                return buffer.ToArray();
            }
        }
    }
}
