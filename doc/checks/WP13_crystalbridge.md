# WP13 – CrystalBridge on the host reports and the corpus

Status: **done: all 46 host reports convert into valid report definitions; T-CB-01 and T-CB-02 passed on the corpus** · Date: 2026-11-29 · Plan: [implementation_plan.md](../implementation_plan.md) §4.1

Report names and data stay in `local/` (spec §10). Crystal Reports runtime 13.0.4000.

## Results

| Run | Result |
|---|---|
| `extract`, 46 host reports (with database) | **46 valid**, no unsupported and no untranslated item; all 41 pictures extracted |
| `extract`, corpus (T-CB-02) | 551 reports, no exception: **548 valid**, 3 with only SR2201 untranslated formulas, 0 invalid |
| `inventory`, corpus (T-CB-01) | 551 reports, 0 errors; the figures of spec §12 ± the 14 reports added since (below) |
| `eval-formulas`, whole conformance suite | 2,007 results over all runs, **0 differences** to the committed texts (206 of them in runs the case skips) |
| `render --database`, S3's five reports | level 1 passes on all five; level 2: R1–R3 100 %, R4 99.9 % (as in S3), R5 see below |
| `render --data` with an `export-data` snapshot, R1 | level 1 passes, level 2 100 % against `sr dump-layout --data` with the exported rows |
| `sr render` of the converted host reports against the test copy | 43 of 46 render; two read tables the test copy does not have; one prints the whole table without the host's selection and was not run |

**R5** (tied sort keys, Q38): level 2 was 64.9, 85.6 and 88.6 % in runs of the same report file, and the S3 prototype's definition gives the same 85.6 % on the same day. SQL Server returns tied records in changing order; the score says nothing about the converter. Rendered from one exported snapshot, the two definitions differ only where the area rule below applies.

**Inventory against spec §12** (551 against 537 and 546 reports): subreports 257 in 119 reports; objects per report 62.8 on average, 187 at most; groups 480, at most 5 levels; details with several sections 294; suppress blank section 349; running totals Sum 206, Count 85, Maximum 77, Average 4; record selection 198 reports (main report or subreport; §12 counted 260 also where the selection is only a comment); `Previous` 72; can grow 266; lines spanning sections 82; pictures 93; joins 456; `PageNofM` 208; links "Advance" 43; no minus sign 29; no leading zero 142. One correction: 28 groups in the corpus are date groups "for each day" (none in a host report); the first inventory, through the engine API, showed them as "any change".

## Findings

(C) concerns the converter, (E) the engine, (T) tooling.

### Crystal rules found with generated reports

Reports generated through RAS from SAP's blank template, read from Crystal's PDF output. The text export is no reference for pages: it ignores area keep-together and treats the first group's page break differently.

1. **(C) Area page breaks are real.** New Page Before/After and Reset Page Number of an **area** were not converted by K15/S3. 27 host reports set New Page After on a group footer area. In an area with one section, Crystal stores the section's own flags at the area.
   - They act also when all sections of a group header, details or group footer area are suppressed, or the area is hidden or suppressed, by flag or by formula.
   - Report header and report footer break only when they print.
   - No effect: before the report header, after the report footer, after the page footer. Crystal's designer sets these by default.
   - A page break with nothing printed after it adds no page, as in the engine.
   - The converter puts the break on the area's last (first) section, or on an empty section next to it when that one can be suppressed.
2. **(C) Area keep-together** acts in group header, group footer, details and report footer (AD31). K15/S3 had written it as section keep-together. A host report's page confirms the new form.
3. **(C) Comment-only and area formulas:** a formula that is only a comment counts as none; an area's suppress formula joins the section's with `or`.
4. **(T) `SetDataSource(DataSet)` finds tables by their database name.** A table with another alias silently stays on its old data source. CrystalBridge binds table by table (`Table.SetDataSource`).
5. **(T) The database redirect** (`ApplyLogOnInfo`, as the hosts do) works, but `LogOnInfo` still shows the old database afterwards; CrystalBridge checks it with `TestConnectivity`.
6. **(T) Removing report objects through RAS corrupts the runtime's memory.** The picture export hides sections instead and saves the report before it binds data. It needs no database: one made-up row per table, without links.

### Conversion gaps closed

7. **(C) Running totals** evaluated or reset by a formula (`OnFormula`), subreport links (`Links.xml`), box fill, border order, group sort direction, date groups per day, `Group/@keepTogether`.
8. **(C) Unused formulas:** Crystal keeps formulas it never compiled (type "unknown", 28 host reports); most refer to fields that no longer exist. The converter leaves out those that do not compile and are not used, and infers the type of the others.
9. **(C) Unused parameters** need no value in Crystal: left out in subreports, with a default in the main report, where hosts set parameters by position.
10. **(C) Unenforced links (AD41):** Crystal's SQL leaves out a table in 7 host reports; their links are written `enforced="false"`. For subreports with links Crystal gives no SQL without a parent record; the log lists them.
11. **(C) Sort keys (Q38):** 33 host reports have sort keys that are not unique by the test copy's keys, 12 read a table without any unique key.

### Engine

12. **(E, fixed) Summaries over a group on a formula**, `Sum({t.x}, {@f})`, were SR2003/SR1106. 5 host reports and 71 further corpus reports use them. The second argument may now be the formula a group is on, and a declared summary may have any group as its scope.
13. **(E, fixed) An untranslated formula** (SR2201) is no longer compiled, so it causes no follow-up errors.
14. **(E, open) Numbers too wide for their field:** Crystal prints `########` unless "Allow Field Clipping" is on. The engine clips the text, which can show a wrong number. RAS does not expose the option. Spec **Q42**, decided 2026-11-29: as Crystal, with an attribute to allow clipping; WP8 follow-up, a Crystal case first.
15. **(E, open) Page height:** Crystal puts A4 at 841.9 pt (16,838 twips); the engine uses 841.89 pt. In a 59-page invoice a row ends exactly at 745.85 pt: it fits for Crystal and misses by 0.01 pt in the engine, which shifts the rows of 13 pages and adds a page. WP8 follow-up.
16. **(E, open) A report without records:** Crystal printed nothing for one host report; the engine prints a page with header and footer. The option "Suppress Printing If No Records" is not in the RAS model. To be checked per report in WP15 (test plan §5, edge case empty result).

### Other

17. **(T, fixed) `sr.exe` could not reach SQL Server** since WP12: the trimmed `runtimes` folder lacked the Windows assembly of Microsoft.Data.SqlClient. The tests ran in their own process and did not notice; a test now checks the built tool.
18. **Two live host reports read tables that the test copy does not have.** One of the tables is named nowhere in the hosts' current code. **Owner, 2026-11-29: both reports are still in use** and stay in the host report list; that table name is outdated, and the report shall read the existing table of the same kind (owner, 2026-11-29). With the name corrected it renders in both engines, but not with the same records: Crystal prints 39 pages, the converted report 1 (the joined table has one row in the test copy). Whether Crystal leaves that table out, or joins it in another way, is not settled; Crystal gave no SQL for this report because of the missing table. WP25 checks it. The other report's parity run needs the definition of its missing table (WP25).
19. Two host reports use the font "Arial (W1)" (Q35 expected none); they are written as Arial.

## Use

`tools/SimpleReports.CrystalBridge` (`CrystalBridge --help`); defaults in `local/crystalbridge.json`. The area experiments are not kept: their cases are listed in `ConverterTests.AreaBreaks`.
