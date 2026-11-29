# Formula conformance suite (T-FX-CONF)

Crystal's behaviour is normative (spec Q26). Every case here is a synthetic formula that Crystal Reports evaluated, with the text Crystal showed for it. `ConformanceTests` (in `SimpleReports.Core.Tests`) runs every case through the engine and compares the text. The cases contain no corpus material, so they and their results are public (test plan §4.2).

## Files

- `record.json` – the one record of table `T` that every case reads, and the runs: report options and culture per run. `column` names the DataSet column type Crystal reads where `type` does not say it (`decimal`, `int`, `short`).
- `k8-*.cases.json` – the 337 cases of check K8 ([doc/checks/K8_semantics.md](../../doc/checks/K8_semantics.md)), runs `base`, `ci0`, `nd1`, `ond1`, `enus`.
- `wp3-*.cases.json` – 274 cases from the WP3 probes (K8 addendum), run `base` (the null-reference cases also `nd1` and `ond1`).

## Case format

```json
{
  "id": "t09",
  "type": "string",
  "formula": "ToText(1234.5, \"0\")",
  "expected": "1234"
}
```

- `type` is the type the harness declared for the formula field. The engine compiles every case as a named formula `{@id}` of that type, so a case may refer to another case of the same file (`{@h01}`).
- A database field shown directly has `"field": "T.n1"` instead of `type` and `formula`; `format` is the field format the converter writes (spec Q32).
- `expected` is one string when all runs agree, otherwise an object with `base` and the runs that differ from it. `#ERROR <message>` means Crystal failed (a compile or runtime error); the engine must fail too, the message is informational.
- `skip` lists runs a case does not apply to, with the reason: field-free formulas in `enus` (Crystal evaluates constant formulas when the report is saved, in the template's German locale; K8 lesson 3), functions outside the library, and the accepted differences listed in the K8 addendum.

## Adding cases

Every formula difference found later adds a case (test plan §4.2). On the dev PC, add the case without `expected` to a file (ids are unique across the suite), let Crystal evaluate it and look at the result:

```
tools/SimpleReports.CrystalBridge/bin/Release/net48/CrystalBridge.exe eval-formulas tests/conformance/wp3-functions.cases.json
tools/SimpleReports.CrystalBridge/bin/Release/net48/CrystalBridge.exe eval-formulas tests/conformance/wp3-functions.cases.json --write
```

Without `--write` the command lists the differences between Crystal and the file; over the whole folder it checks that the suite still shows what Crystal shows. Cases of one file may refer to each other as formulas (`{@h01}`).
