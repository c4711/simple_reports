using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace SimpleReports.Synth
{
    public static class Program
    {
        public static int Main(string[] args) => Run(args, Console.Out, Console.Error);

        public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
        {
            if (args.Length == 0 || args[0] == "-h" || args[0] == "--help" || args[0] == "help")
            {
                WriteUsage(stdout);
                return 0;
            }

            string command = args[0].ToLowerInvariant();
            string[] rest = args.Skip(1).ToArray();

            try
            {
                return command switch
                {
                    "schema" => RunSchema(rest, stdout, stderr),
                    "fill" => RunFill(rest, stdout, stderr),
                    _ => UsageError($"Unknown command '{args[0]}'. Expected 'schema' or 'fill'.", stderr)
                };
            }
            catch (SynthGuardException ex)
            {
                stderr.WriteLine(ex.Message);
                return 1;
            }
            catch (Exception ex)
            {
                stderr.WriteLine($"Error: {ex.Message}");
                return 1;
            }
        }

        private static int RunSchema(string[] args, TextWriter stdout, TextWriter stderr)
        {
            string? sourceServer = null;
            string? sourceDatabase = null;
            string? targetServer = null;
            string? targetDatabase = null;
            string? tablesFile = null;
            string? configPath = null;
            bool allTables = false;
            var reportPaths = new List<string>();

            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "-h":
                    case "--help":
                        WriteUsage(stdout);
                        return 0;
                    case "--source-server":
                        if (!TryNext(args, ref i, out sourceServer)) return UsageError("Missing value for --source-server.", stderr);
                        break;
                    case "--source-database":
                        if (!TryNext(args, ref i, out sourceDatabase)) return UsageError("Missing value for --source-database.", stderr);
                        break;
                    case "--server":
                        if (!TryNext(args, ref i, out targetServer)) return UsageError("Missing value for --server.", stderr);
                        break;
                    case "--database":
                        if (!TryNext(args, ref i, out targetDatabase)) return UsageError("Missing value for --database.", stderr);
                        break;
                    case "--tables":
                        if (!TryNext(args, ref i, out tablesFile)) return UsageError("Missing value for --tables.", stderr);
                        break;
                    case "--reports":
                        if (!TryNext(args, ref i, out string? repPath)) return UsageError("Missing value for --reports.", stderr);
                        reportPaths.Add(repPath!);
                        break;
                    case "--all":
                        allTables = true;
                        break;
                    case "--config":
                        if (!TryNext(args, ref i, out configPath)) return UsageError("Missing value for --config.", stderr);
                        break;
                    default:
                        return UsageError($"Unknown option '{args[i]}' for 'schema'.", stderr);
                }
            }

            SynthConfig config = SynthConfig.Load(configPath);
            sourceServer ??= config.SourceServer;
            sourceDatabase ??= config.SourceDatabase;
            targetServer ??= config.SynthServer ?? sourceServer;
            targetDatabase ??= config.SynthDatabase;

            if (string.IsNullOrWhiteSpace(sourceServer)) return UsageError("Source server is required (--source-server or local/synth.json).", stderr);
            if (string.IsNullOrWhiteSpace(sourceDatabase)) return UsageError("Source database is required (--source-database or local/synth.json).", stderr);
            if (string.IsNullOrWhiteSpace(targetServer)) return UsageError("Target server is required (--server or local/synth.json).", stderr);
            if (string.IsNullOrWhiteSpace(targetDatabase)) return UsageError("Target database is required (--database or local/synth.json).", stderr);

            List<string>? requestedTables = null;
            if (!allTables)
            {
                var tableSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (!string.IsNullOrWhiteSpace(tablesFile))
                {
                    foreach (string t in SchemaCopier.LoadTableListFromFile(tablesFile))
                        tableSet.Add(t);
                }
                if (reportPaths.Count > 0)
                {
                    foreach (string t in SchemaCopier.DiscoverTablesFromReports(reportPaths))
                        tableSet.Add(t);
                }
                if (tableSet.Count == 0 && config.Tables != null && config.Tables.Count > 0)
                {
                    foreach (string t in config.Tables)
                        tableSet.Add(t);
                }
                if (tableSet.Count == 0 && config.Reports != null && config.Reports.Count > 0)
                {
                    foreach (string t in SchemaCopier.DiscoverTablesFromReports(config.Reports))
                        tableSet.Add(t);
                }

                if (tableSet.Count > 0)
                {
                    requestedTables = tableSet.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList();
                }
            }

            int count = SchemaCopier.CopySchemas(sourceServer, sourceDatabase, targetServer, targetDatabase, requestedTables, stdout);
            stdout.WriteLine($"Copied {count} table schema(s) into '{targetDatabase}'.");
            return 0;
        }

        private static int RunFill(string[] args, TextWriter stdout, TextWriter stderr)
        {
            string? profilePath = null;
            string? targetServer = null;
            string? targetDatabase = null;
            string? configPath = null;
            int? seedOverride = null;

            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "-h":
                    case "--help":
                        WriteUsage(stdout);
                        return 0;
                    case "--server":
                        if (!TryNext(args, ref i, out targetServer)) return UsageError("Missing value for --server.", stderr);
                        break;
                    case "--database":
                        if (!TryNext(args, ref i, out targetDatabase)) return UsageError("Missing value for --database.", stderr);
                        break;
                    case "--seed":
                        if (!TryNext(args, ref i, out string? seedText)) return UsageError("Missing value for --seed.", stderr);
                        if (!int.TryParse(seedText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int s))
                            return UsageError($"Invalid integer for --seed: '{seedText}'.", stderr);
                        seedOverride = s;
                        break;
                    case "--config":
                        if (!TryNext(args, ref i, out configPath)) return UsageError("Missing value for --config.", stderr);
                        break;
                    default:
                        if (args[i].StartsWith("-", StringComparison.Ordinal))
                            return UsageError($"Unknown option '{args[i]}' for 'fill'.", stderr);
                        if (profilePath != null)
                            return UsageError($"Unexpected argument '{args[i]}'.", stderr);
                        profilePath = args[i];
                        break;
                }
            }

            if (string.IsNullOrWhiteSpace(profilePath))
                return UsageError("Profile JSON path is required: sr-synth fill <profile.json>.", stderr);

            SynthConfig config = SynthConfig.Load(configPath);
            targetServer ??= config.SynthServer ?? config.SourceServer;
            targetDatabase ??= config.SynthDatabase;

            if (string.IsNullOrWhiteSpace(targetServer)) return UsageError("Target server is required (--server or local/synth.json).", stderr);
            if (string.IsNullOrWhiteSpace(targetDatabase)) return UsageError("Target database is required (--database or local/synth.json).", stderr);

            SynthProfile profile = SynthProfile.Load(profilePath);
            GeneratedDataset dataset = DatabaseFiller.Fill(targetServer, targetDatabase, profile, seedOverride, stdout);
            int totalRows = dataset.Tables.Sum(t => t.Rows.Count);
            stdout.WriteLine($"Filled {dataset.Tables.Count} table(s) ({totalRows} total rows, seed {dataset.Seed}) in '{targetDatabase}'.");
            return 0;
        }

        private static bool TryNext(string[] args, ref int index, out string? value)
        {
            if (index + 1 >= args.Length)
            {
                value = null;
                return false;
            }
            value = args[++index];
            return true;
        }

        private static int UsageError(string message, TextWriter stderr)
        {
            stderr.WriteLine(message);
            stderr.WriteLine("Run 'sr-synth --help' for usage.");
            return 2;
        }

        private static void WriteUsage(TextWriter output)
        {
            output.WriteLine("sr-synth - Synthetic parity data tool for SimpleReports (architecture §13.4)");
            output.WriteLine();
            output.WriteLine("Usage:");
            output.WriteLine("  sr-synth schema [--source-server <srv>] [--source-database <db>]");
            output.WriteLine("                  [--server <srv>] [--database <db>]");
            output.WriteLine("                  [--tables <file>] [--reports <file-or-dir>] [--all] [--config <file>]");
            output.WriteLine();
            output.WriteLine("  sr-synth fill <profile.json> [--server <srv>] [--database <db>] [--seed <int>] [--config <file>]");
        }
    }
}
