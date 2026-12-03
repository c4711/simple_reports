using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SimpleReports.Synth
{
    /// <summary>
    /// Per-report synthetic data profile (<c>local/synth/&lt;report&gt;.profile.json</c>, architecture §13.4, test plan §5.1).
    /// </summary>
    public sealed class SynthProfile
    {
        [JsonPropertyName("seed")]
        public int Seed { get; set; } = 42;

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("tables")]
        public List<TableProfile> Tables { get; set; } = new List<TableProfile>();

        [JsonPropertyName("links")]
        public List<LinkProfile> Links { get; set; } = new List<LinkProfile>();

        [JsonPropertyName("cases")]
        public List<string>? Cases { get; set; }

        [JsonPropertyName("parameterSets")]
        public List<ParameterSetProfile>? ParameterSets { get; set; }

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        public static SynthProfile Load(string path)
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            return Parse(json);
        }

        public static SynthProfile Parse(string json)
        {
            SynthProfile? profile = JsonSerializer.Deserialize<SynthProfile>(json, JsonOptions);
            if (profile == null)
                throw new InvalidOperationException("Profile JSON deserialized to null.");
            return profile;
        }
    }

    public sealed class TableProfile
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("rows")]
        public int Rows { get; set; } = 10;

        [JsonPropertyName("sortKeys")]
        public List<string>? SortKeys { get; set; }

        [JsonPropertyName("uniqueBy")]
        public List<string>? UniqueBy { get; set; }

        [JsonPropertyName("allowTies")]
        public bool AllowTies { get; set; }

        [JsonPropertyName("columns")]
        public Dictionary<string, ColumnRule>? Columns { get; set; }

        /// <summary>
        /// Explicit rows inserted before/alongside generated rows to guarantee exact edge cases
        /// (e.g. specific formula combinations, boundary values, or SC10 overflow strings).
        /// Omitted columns are filled deterministically by the generator.
        /// </summary>
        [JsonPropertyName("explicitRows")]
        public List<Dictionary<string, JsonElement>>? ExplicitRows { get; set; }
    }

    public sealed class ColumnRule
    {
        /// <summary>Explicit domain values (literals from selection/conditional formulas).</summary>
        [JsonPropertyName("values")]
        public List<JsonElement>? Values { get; set; }

        /// <summary>Alias for <see cref="Values"/>.</summary>
        [JsonPropertyName("inList")]
        public List<JsonElement>? InList { get; set; }

        /// <summary>Optional positive weights parallel to <see cref="Values"/>/<see cref="InList"/>.</summary>
        [JsonPropertyName("weights")]
        public List<double>? Weights { get; set; }

        /// <summary>If true, cycles through <see cref="Values"/> in order so every domain value is guaranteed to appear.</summary>
        [JsonPropertyName("cycleValues")]
        public bool CycleValues { get; set; }

        /// <summary>Constant value for every generated row.</summary>
        [JsonPropertyName("fixed")]
        public JsonElement? Fixed { get; set; }

        /// <summary>Fraction in [0, 1] of rows that receive NULL (only honored if column is nullable).</summary>
        [JsonPropertyName("nullRate")]
        public double? NullRate { get; set; }

        [JsonPropertyName("min")]
        public JsonElement? Min { get; set; }

        [JsonPropertyName("max")]
        public JsonElement? Max { get; set; }

        [JsonPropertyName("range")]
        public RangeRule? Range { get; set; }

        [JsonPropertyName("minLength")]
        public int? MinLength { get; set; }

        [JsonPropertyName("maxLength")]
        public int? MaxLength { get; set; }

        /// <summary>
        /// Generates strings both around and beyond this character width (clamped to column capacity)
        /// to exercise clipping and wrapping (SC10).
        /// </summary>
        [JsonPropertyName("overflowWidth")]
        public int? OverflowWidth { get; set; }

        /// <summary>Fraction in [0, 1] of generated strings that include line breaks (SC10).</summary>
        [JsonPropertyName("multilineRate")]
        public double? MultilineRate { get; set; }

        /// <summary>
        /// Date generation mode for datetime/datetime2 columns:
        /// <c>midnightAndTime</c> (default for datetime columns — emits both 00:00:00 and non-midnight times),
        /// <c>midnight</c> (always 00:00:00), or <c>dateTime</c> (always non-midnight time).
        /// </summary>
        [JsonPropertyName("dateMode")]
        public string? DateMode { get; set; }

        /// <summary>Optional string prefix for generated strings or sequence values.</summary>
        [JsonPropertyName("prefix")]
        public string? Prefix { get; set; }

        /// <summary>When set, generates a deterministic sequence starting at this integer.</summary>
        [JsonPropertyName("sequenceStart")]
        public long? SequenceStart { get; set; }

        [JsonPropertyName("sequenceStep")]
        public long SequenceStep { get; set; } = 1;

        [JsonPropertyName("unique")]
        public bool Unique { get; set; }
    }

    public sealed class RangeRule
    {
        [JsonPropertyName("min")]
        public JsonElement? Min { get; set; }

        [JsonPropertyName("max")]
        public JsonElement? Max { get; set; }
    }

    public sealed class LinkProfile
    {
        [JsonPropertyName("parentTable")]
        public string ParentTable { get; set; } = string.Empty;

        [JsonPropertyName("childTable")]
        public string ChildTable { get; set; } = string.Empty;

        [JsonPropertyName("pairs")]
        public List<LinkFieldPair> Pairs { get; set; } = new List<LinkFieldPair>();

        [JsonPropertyName("distribution")]
        public LinkDistribution? Distribution { get; set; }
    }

    public sealed class LinkFieldPair
    {
        [JsonPropertyName("parentColumn")]
        public string ParentColumn { get; set; } = string.Empty;

        [JsonPropertyName("childColumn")]
        public string ChildColumn { get; set; } = string.Empty;
    }

    public sealed class LinkDistribution
    {
        /// <summary>Number of parents that receive 0 child rows (SC1).</summary>
        [JsonPropertyName("zero")]
        public int Zero { get; set; }

        /// <summary>Number of parents that receive exactly 1 child row (SC2).</summary>
        [JsonPropertyName("one")]
        public int One { get; set; }

        /// <summary>Number of parents that receive <see cref="FewMin"/>..<see cref="FewMax"/> child rows (SC3).</summary>
        [JsonPropertyName("few")]
        public int Few { get; set; }

        [JsonPropertyName("fewMin")]
        public int FewMin { get; set; } = 2;

        [JsonPropertyName("fewMax")]
        public int FewMax { get; set; } = 5;

        /// <summary>Number of parents that receive <see cref="ManyMin"/>..<see cref="ManyMax"/> child rows (SC4/SC5).</summary>
        [JsonPropertyName("many")]
        public int Many { get; set; }

        [JsonPropertyName("manyMin")]
        public int ManyMin { get; set; } = 45;

        [JsonPropertyName("manyMax")]
        public int ManyMax { get; set; } = 65;

        /// <summary>Min/max child rows for any remaining parents not allocated to zero/one/few/many.</summary>
        [JsonPropertyName("defaultMin")]
        public int DefaultMin { get; set; } = 1;

        [JsonPropertyName("defaultMax")]
        public int DefaultMax { get; set; } = 3;

        /// <summary>Additional child rows with NULL in the first nullable link column (SC1).</summary>
        [JsonPropertyName("nullLinkCount")]
        public int NullLinkCount { get; set; }

        /// <summary>Additional child rows whose link values do not match any parent row (SC1).</summary>
        [JsonPropertyName("unmatchedCount")]
        public int UnmatchedCount { get; set; }
    }

    public sealed class ParameterSetProfile
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("params")]
        public Dictionary<string, string>? Params { get; set; }

        [JsonPropertyName("select")]
        public string? Select { get; set; }

        [JsonPropertyName("culture")]
        public string? Culture { get; set; }
    }
}
