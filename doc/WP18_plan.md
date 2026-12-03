# WP18 Execution Plan: Synthetic Parity Data (`sr-synth`)

**Target work package:** WP18 (`doc/implementation_plan.md` §4.1)  
**Primary references:** `doc/architecture.md` §13.4 (AD36), `doc/test_plan.md` §5.1 (T-SYN-01…04, SC1–SC10), `doc/feature_description.md` §8.3 & Q40  
**Repository rules:** Read and follow `CLAUDE.md` in full before making any edits.  
**Learnings log:** Document all learnings, design trade-offs, pitfalls, and findings experienced during WP18 in `doc/learnings/WP18.md` (strictly anonymized per `CLAUDE.md` §1.1 — no proprietary report, host, server, database, table, or column names).

---

## 1. Prerequisites & Branching

1. **Branching (`CLAUDE.md` §3):** Create a dedicated branch from `main` (e.g. `wp18-synthetic-parity-data`). Do not commit or push unless the owner asks.
2. **Confidentiality (`CLAUDE.md` §1.1):**
   - All host report names, `.report.xml` / `.conversion.json` files, table/column names, server/database names, and `local/synth/*.profile.json` files stay strictly inside `local/` (git-ignored).
   - Tracked files (`src/`, `tools/`, `tests/`, `doc/learnings/WP18.md`, `doc/checks/WP18_synth.md`, `doc/work_log.md`) must use generic labels only (e.g. "Batch 1 Report A", "Subreport Report B", "Table 1").
3. **Already built (do not re-implement):**
   - `sr render --coverage`, `sr dump-layout --coverage`, `sr diff --coverage` (`T-SYN-03`, built in WP26.1, tested in `tests/SimpleReports.Cli.Tests/CoverageTests.cs` and `RenderSqlTests.CoverageCountsPushedConjuncts`).
   - `CrystalBridge render --database` and `CrystalBridge extract --database` (`tools/SimpleReports.CrystalBridge`).
   - `sr diff` levels 1–3 and `--batch` (`tools/SimpleReports.Compare`).

---

## 2. Deliverables

1. **CLI tool `tools/SimpleReports.Synth/SimpleReports.Synth.csproj` (`sr-synth`)**
   - `OutputType`: `Exe`, `TargetFramework`: `net10.0`, `AssemblyName`: `sr-synth`, `IsPackable`: `false`.
   - Added to `SimpleReports.sln` (following `tools/SimpleReports.PrintCheck` and `tools/SimpleReports.Compare` conventions).
   - Uses `Microsoft.Data.SqlClient` (central package version from `Directory.Packages.props`).
   - Optionally references `SimpleReports.Core` if inspecting `.report.xml` definitions directly (e.g. to discover referenced tables, links, parameters, or formula literals).
2. **Automated tests `tests/SimpleReports.Synth.Tests/SimpleReports.Synth.Tests.csproj`**
   - Added to `SimpleReports.sln`, `net10.0`, xunit.
   - Unit tests (no SQL Server required) + SQL Server integration tests (`[Trait("Category", "Sql")]`) using `SR_TEST_SQLSERVER` (default `.\SQLEXPRESS`), following the pattern in `tests/SimpleReports.Data.SqlServer.Tests/SqlServerFixture.cs`.
   - Covers `T-SYN-01`, `T-SYN-02`, and `T-SYN-04` (and verifies `T-SYN-03` remains green).
3. **Two end-to-end parity profiles in `local/synth/` (git-ignored)**
   - Profile 1: one simple Batch 1 report without sufficient test-copy data (from `local/wp15/batches.md`).
   - Profile 2: one host report with subreports (exercising SC1–SC10 and `--coverage`).
4. **Documentation & closing artifacts**
   - `doc/learnings/WP18.md` — all learnings recorded during WP18.
   - `doc/checks/WP18_synth.md` — anonymized end-to-end parity & `--coverage` report for the two first profiles.
   - Updates to `doc/work_log.md`, `doc/implementation_plan.md`, and (if CLI/profile contract details are finalized) `doc/architecture.md` / `doc/test_plan.md`.

---

## 3. Detailed Implementation Steps

### Step 1: Configuration & Database Guard (`T-SYN-04`)
1. **Configuration (`local/`):**
   - Support reading defaults from `local/crystalbridge.json` and/or `local/synth.json` (e.g., `server`, `database` for the read-only local test copy, plus `synthServer` / `synthDatabase` for the synthetic target), with explicit CLI flags (`--source-server`, `--source-database`, `--server`, `--database`) taking precedence.
   - Never hardcode any server, database, or table name in source code or tests.
2. **Extended Property Guard (`architecture.md` §13.4, `T-SYN-04`):**
   - Define a constant extended property name: `SimpleReports.Synth`.
   - **`sr-synth schema`:**
     - Connects to the source database read-only (`ApplicationIntent=ReadOnly` in connection string; only `SELECT` against `sys.*` / `INFORMATION_SCHEMA.*` catalog views).
     - Checks if the target database exists on the target server:
       - If it **does not exist**: creates it (`CREATE DATABASE [<target>] COLLATE Latin1_General_CI_AS`) and immediately sets the database-level extended property `SimpleReports.Synth` (`EXEC sys.sp_addextendedproperty @name = N'SimpleReports.Synth', @value = N'1'`).
       - If it **already exists**: queries `sys.extended_properties WHERE class = 0 AND name = N'SimpleReports.Synth'`. If missing, **abort immediately with a non-zero exit code** and a clear error message. Do not alter or drop anything.
   - **`sr-synth fill`:**
     - Before truncating or modifying any table, connects to the target database and verifies `sys.extended_properties` has `SimpleReports.Synth` (`class = 0`).
     - If the database does not exist or lacks the property, **abort immediately with a non-zero exit code** without touching any data.

### Step 2: `sr-synth schema` — Schema Extraction & Creation
1. **Table discovery:**
   - Accept `--tables <file>` (one table name per line or JSON list), `--reports <folder-or-file>` (extracts unique table names from `.report.xml` `<Table>` elements), or `--all` / default list from `local/` config.
2. **Metadata read from source (read-only):**
   - For each table (schema + table name, e.g. `dbo.TableName`):
     - Columns: ordinal, name, SQL data type (`sys.types`), `max_length`, `precision`, `scale`, `is_nullable`, `is_identity`, `is_computed`, default constraint (if any), collation.
     - Primary key and unique indexes (`sys.indexes`, `sys.index_columns`), including column order and sort direction.
     - Skip computed columns on `INSERT` (or generate matching schema without breaking inserts); handle `IDENTITY` columns cleanly (either omit `IDENTITY` in the synthetic copy when explicit IDs are needed for deterministic links, or use `SET IDENTITY_INSERT ... ON` during `fill` — document the chosen approach in `doc/learnings/WP18.md`).
3. **Target DDL application:**
   - Drop/recreate or `CREATE TABLE` if not exists in the marked target database, then create PKs and unique indexes.
   - Ensure idempotency when re-running `sr-synth schema` on an already-marked synthetic database.

### Step 3: Profile Format (`local/synth/<report>.profile.json`)
Design a clean, human/agent-editable JSON schema for per-report profiles (`architecture.md` §13.4, `test_plan.md` §5.1):
- `seed` (integer, e.g. `42`): fixed seed for deterministic generation (`T-SYN-01`).
- `tables`: array/map of tables to populate, with:
  - `rows`: base row count (for root/parent tables).
  - `sortKeys` / `uniqueBy`: columns that must remain unique unless `allowTies: true` (spec Q38).
  - `columns`: per-column generation rules:
    - `values` / `inList`: explicit literals or weighted domain values (taken from selection & conditional formulas).
    - `nullRate`: fraction of `NULL` rows (only if column is nullable).
    - `minLength` / `maxLength` / `overflowWidth`: string lengths up to and beyond field width, plus multi-line `\n` strings (SC10).
    - `dateMode`: e.g. `midnightAndTime` for `Date` fields over `datetime` columns (generates both `00:00:00` and non-midnight timestamps).
    - `range`: min/max for numeric/date types.
- `links`: parent → child relationships (supporting up to 5 link field pairs per `test_plan.md` §5.1 SC8):
  - `parentTable`, `childTable`, `pairs` (`[{ parentColumn, childColumn }]`).
  - `distribution`: child rows per parent — supports `0` (unmatched / no children, SC1), `1` (SC2), `few` (e.g. 2–5, SC3), `many` (e.g. 40–100+ to span > 1 page, SC4/SC5), and explicit `nullLinkCount` (SC1).
- `cases` (optional metadata/tags for SC1–SC10) and `parameterSets` (typical, empty, edge case) for documentation and parity runner convenience.

### Step 4: `sr-synth fill <profile.json>` — Deterministic Row Generation (`T-SYN-01`, `T-SYN-02`)
1. **Determinism (`T-SYN-01`):**
   - Use a deterministic PRNG seeded from `profile.seed` (or `--seed` CLI override), e.g. a dedicated `SplitMix64` / `XorShift` or seeded `System.Random` with fixed-order iteration (never unordered `Dictionary`/`HashSet` enumeration).
   - Verify that two runs with the same profile and seed produce byte-identical table contents.
2. **Truncation & Insertion:**
   - Verify the `SimpleReports.Synth` guard first.
   - Truncate (or `DELETE` if FK constraints exist) all tables in the target database (or all tables listed in the profile, plus any other tables in the synthetic DB so no stale rows from a previous report remain).
   - Generate parent tables first, then child tables using the generated parent link keys.
   - Enforce column constraints:
     - Respect `max_length` (accounting for `nvarchar` vs `varchar` bytes/chars), `precision`/`scale` for `decimal`/`numeric`, `datetime` range (`1753-01-01`..`9999-12-31`), `smalldatetime` range, `bit`, `money`, etc.
     - Respect `NOT NULL` constraints.
     - Enforce uniqueness on PKs, unique indexes, and declared `sortKeys` (unless `allowTies` is set).
   - Insert rows using parameterized `SqlCommand` or `SqlBulkCopy` inside a transaction.

### Step 5: Tests (`T-SYN-01`, `T-SYN-02`, `T-SYN-04`)
In `tests/SimpleReports.Synth.Tests`:
1. **`T-SYN-01` (Determinism):** Running the generator twice with the same profile and seed produces identical row sets across all tables.
2. **`T-SYN-02` (Schema & Link Conformance):**
   - Generated values fit column SQL types, lengths, precision/scale, nullability, PKs, and unique indexes.
   - Multi-field links (test with 2–5 field pairs) match parent keys on every child row, except rows explicitly configured for SC1 (0 children, null link, or unmatched link).
   - `datetime` columns with `midnightAndTime` produce both midnight and non-midnight values.
3. **`T-SYN-04` (Guard & Read-Only Source):**
   - Create a temporary test database **without** the `SimpleReports.Synth` extended property and insert a sentinel row.
   - Run `sr-synth schema` and `sr-synth fill` targeting that database; assert both exit non-zero and the sentinel row is untouched.
   - Verify `sr-synth schema` creates and marks a new database, and `sr-synth fill` succeeds on it.
   - Drop temporary test databases in `Dispose()`.
4. **`T-SYN-03`:** Confirm existing `CoverageTests` and `RenderSqlTests.CoverageCountsPushedConjuncts` pass.

### Step 6: End-to-End Parity Runs on Two First Reports
1. Pick from `local/wp15/batches.md`:
   - **Report 1:** One simple Batch 1 report without sufficient test-copy data.
   - **Report 2:** One host report with subreports.
2. Run `sr-synth schema` (against the local test copy) to create the marked synthetic parity database.
3. Author `local/synth/<report1>.profile.json` and `local/synth/<report2>.profile.json` from the converted `.report.xml` definitions, covering:
   - Typical, empty (`0` rows / empty parameter set), and edge-case parameter sets.
   - All applicable SC1–SC10 cases for the subreport report.
4. For each report and parameter set:
   - Run `sr-synth fill <profile>`.
   - Run `CrystalBridge render --database <synthDb> ...` (remember: CrystalBridge runs in `net48` / Windows PowerShell, not `pwsh` if scripting Crystal).
   - Run `sr render --database <synthDb> --coverage ...`.
   - Run `sr diff <crystal.pdf> <ours.pagemodel.json> ...`.
5. Inspect `--coverage` output; extend the profile until every reachable conditional formula and selection conjunct is both `true > 0` and `false > 0` (note any structurally unreachable branches).
6. Record anonymized findings, coverage counts, and `sr diff` verdicts in `doc/checks/WP18_synth.md`.

---

## 4. Verification & Closing Checklist (`CLAUDE.md` §1.2, §3)

Before finishing WP18:
1. Run `.\tools\check-corpus.ps1` and verify zero confidentiality violations across all tracked files (including `doc/learnings/WP18.md` and `doc/checks/WP18_synth.md`).
2. Run `.\build.ps1 -RequireSql` (or `.\build.ps1` if SQL Server Express is checked separately) and confirm all unit, architecture, conformance, golden, host smoke, and `T-SYN-*` tests pass.
3. Complete `doc/learnings/WP18.md` with all learnings from building `sr-synth` and running the two end-to-end parity profiles.
4. Update `doc/work_log.md` (add `Done <date>` section for WP18) and `doc/implementation_plan.md` (mark WP18 `✅`, update §6 risks RK24/RK26 if touched, and update §7 next steps).
5. If CLI flags or profile schema details were refined beyond `doc/architecture.md` §13.4, update `doc/architecture.md` and `doc/test_plan.md` with "as built" notes and a version bump.
6. Report clearly to the owner what passed, anything skipped, and any engine/converter differences uncovered by the two end-to-end parity runs.
