using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SimpleReports.Synth
{
    /// <summary>
    /// Configuration loaded from <c>local/synth.json</c> (with fallback to <c>local/crystalbridge.json</c>).
    /// Explicit CLI flags always override values from configuration files.
    /// </summary>
    public sealed class SynthConfig
    {
        public string? SourceServer { get; set; }
        public string? SourceDatabase { get; set; }
        public string? SynthServer { get; set; }
        public string? SynthDatabase { get; set; }
        public List<string>? Tables { get; set; }
        public List<string>? Reports { get; set; }

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        public static SynthConfig Load(string? explicitConfigPath = null, string? startDirectory = null)
        {
            var result = new SynthConfig();
            string baseDir = startDirectory ?? Directory.GetCurrentDirectory();

            string? cbPath = FindLocalFile(baseDir, "crystalbridge.json");
            if (cbPath != null)
            {
                try
                {
                    var cb = JsonSerializer.Deserialize<CrystalBridgeConfigDto>(File.ReadAllText(cbPath), JsonOptions);
                    if (cb != null)
                    {
                        if (!string.IsNullOrWhiteSpace(cb.Server))
                        {
                            result.SourceServer = cb.Server;
                            result.SynthServer = cb.Server;
                        }
                        if (!string.IsNullOrWhiteSpace(cb.Database))
                        {
                            result.SourceDatabase = cb.Database;
                        }
                    }
                }
                catch (JsonException ex)
                {
                    throw new InvalidOperationException($"Failed to parse '{cbPath}': {ex.Message}", ex);
                }
            }

            string? synthPath = !string.IsNullOrWhiteSpace(explicitConfigPath)
                ? explicitConfigPath
                : FindLocalFile(baseDir, "synth.json");

            if (synthPath != null && File.Exists(synthPath))
            {
                try
                {
                    var sc = JsonSerializer.Deserialize<SynthConfigDto>(File.ReadAllText(synthPath), JsonOptions);
                    if (sc != null)
                    {
                        if (!string.IsNullOrWhiteSpace(sc.SourceServer)) result.SourceServer = sc.SourceServer;
                        if (!string.IsNullOrWhiteSpace(sc.SourceDatabase)) result.SourceDatabase = sc.SourceDatabase;
                        if (!string.IsNullOrWhiteSpace(sc.SynthServer)) result.SynthServer = sc.SynthServer;
                        else if (!string.IsNullOrWhiteSpace(sc.Server) && string.IsNullOrWhiteSpace(result.SynthServer)) result.SynthServer = sc.Server;
                        if (!string.IsNullOrWhiteSpace(sc.SynthDatabase)) result.SynthDatabase = sc.SynthDatabase;
                        if (sc.Tables != null && sc.Tables.Count > 0) result.Tables = sc.Tables;
                        if (sc.Reports != null && sc.Reports.Count > 0) result.Reports = sc.Reports;
                    }
                }
                catch (JsonException ex)
                {
                    throw new InvalidOperationException($"Failed to parse '{synthPath}': {ex.Message}", ex);
                }
            }
            else if (!string.IsNullOrWhiteSpace(explicitConfigPath))
            {
                throw new FileNotFoundException($"Configuration file not found: '{explicitConfigPath}'.", explicitConfigPath);
            }

            if (string.IsNullOrWhiteSpace(result.SynthServer))
                result.SynthServer = result.SourceServer;

            return result;
        }

        private static string? FindLocalFile(string startDirectory, string fileName)
        {
            string? dir = Path.GetFullPath(startDirectory);
            while (!string.IsNullOrEmpty(dir))
            {
                string candidate = Path.Combine(dir, "local", fileName);
                if (File.Exists(candidate))
                    return candidate;
                DirectoryInfo? parent = Directory.GetParent(dir);
                dir = parent?.FullName;
            }
            return null;
        }

        private sealed class CrystalBridgeConfigDto
        {
            [JsonPropertyName("server")]
            public string? Server { get; set; }

            [JsonPropertyName("database")]
            public string? Database { get; set; }
        }

        private sealed class SynthConfigDto
        {
            [JsonPropertyName("sourceServer")]
            public string? SourceServer { get; set; }

            [JsonPropertyName("sourceDatabase")]
            public string? SourceDatabase { get; set; }

            [JsonPropertyName("server")]
            public string? Server { get; set; }

            [JsonPropertyName("synthServer")]
            public string? SynthServer { get; set; }

            [JsonPropertyName("synthDatabase")]
            public string? SynthDatabase { get; set; }

            [JsonPropertyName("tables")]
            public List<string>? Tables { get; set; }

            [JsonPropertyName("reports")]
            public List<string>? Reports { get; set; }
        }
    }
}
