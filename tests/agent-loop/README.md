# T-CLI-05 – agent loop scenario

Checks spec C5 (self-documentation) the way it is meant to be used: a Claude session that knows nothing about this repository writes a report from a written description, using only what the `sr` command line tells it, until the report renders. Every place where it has to guess is a documentation finding. Run manually once per phase (test plan §4.11).

## Rules for the session

- It starts in an **empty folder** with `sr` on the path and nothing else: no repository, no samples, no `doc/reference.md`, no web search.
- It may run `sr --help`, `sr schema`, `sr schema diagnostics`, `sr functions [names]`, `sr reference`, and `sr validate` / `sr render` (also with `--png` and `--overlay`, and look at the images) / `sr dump-layout` on its own files.
- It writes the report and its sample data itself (`<SampleData>` in the report, or `<name>.data.json` next to it).
- It stops when `sr render` exits with 0 and no errors, or after 15 validate/render runs.

## Procedure

1. `.\tests\agent-loop\start.ps1 [-Task task-01-sales-by-region.md | task-02-delivery-notes.md]` (task 02 needs a subreport) builds the CLI, creates `%TEMP%\sr-agent-loop\<time>\` (outside the repository) with only `sr` in `bin\` and the task as `TASK.md`, and prints the prompt.
2. Open a new Claude Code session **in that folder** (not in the repository; no project memory), and paste the prompt.
3. Do not help. Answer only "decide yourself" to questions.
4. When it is done, fill in the run record below in `doc/checks/T-CLI-05_<date>.md` from the session log, and check the output against the task's acceptance list (look at the PNG images of `sr render --png`, or open the Page Model with `sr-printcheck preview <file>`).
5. Turn each finding into a fix of the XSD documentation, a diagnostic message or `sr functions`, regenerate `doc/reference.md` (`sr reference --out doc/reference.md`), and add it to the record.

## Pass criteria

- The report validates without errors and renders (exit code 0), within 15 runs.
- It meets the task's acceptance list.
- Every guess or wrong attempt is listed as a finding with a fix or a reason why none is needed.

## Run record (template)

```markdown
# T-CLI-05 run <date>: <task>

Engine: sr <version> (`sr --version`), model: <model>.

| # | Command | Result | What the session did next |
|---|---|---|---|
| 1 | sr schema | … | … |

Outcome: valid render after N runs / gave up. Acceptance list: x of y met.

## Findings

| # | Where the session guessed or failed | Cause | Fix |
|---|---|---|---|
```

## Runs

- 2026-11-27, task 01: passed after 2 runs, 12 findings ([record](../../doc/checks/T-CLI-05_2026-11-27.md)).
- 2026-11-27, task 02: passed after 4 runs, 13 findings, 11 fixed the same day; Count over no rows is null as in Crystal ([record](../../doc/checks/T-CLI-05_2026-11-27_task02.md)).

## Tasks

- [task-01-sales-by-region.md](task-01-sales-by-region.md): groups, a formula, conditional formatting, group and grand totals, page numbers, a parameter and a selection.
- [task-02-delivery-notes.md](task-02-delivery-notes.md): a linked subreport, an instance without rows, a subreport across pages, a page per record, German formats.
