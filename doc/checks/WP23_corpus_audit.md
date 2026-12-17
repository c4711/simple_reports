# WP23 – Full-History Corpus-Leak Audit & Public Release Readiness

**Date:** 2026-12-17  
**Branch / base commit audited:** `main` (`e08163e`, 108 commits across all 21 local/remote refs)  
**Risk addressed:** `RK12` (corpus/host confidentiality before making the repository public under MIT)

---

## 1. Full-History Corpus-Leak Audit

The entire Git object graph reachable from `--all` was audited against the private deny-list (`local/denylist.txt`, **661 terms**, whole-word, case-insensitive), forbidden file extensions (`.rpt`, `.conversion.json`, `.bak`, `.mdf`, `.ldf`, `.pfx`, `.snk`, `.key`, `.pem`), the `local/` path boundary, and common secret/local-path patterns.

| Check | Scope | Result |
|---|---|---|
| Branch & tag names (`git for-each-ref`) | 21 refs × 661 deny-list terms | **0 hits** |
| Commit messages (subject & body, `git log --all`) | 108 commits × 661 deny-list terms + `.rpt`/`.conversion.json` filenames | **0 hits** |
| Historical file paths (`git log --all --name-only`) | 638 unique paths × 661 deny-list terms + forbidden extensions + `local/` | **0 hits** |
| All commit trees / blobs (`git grep` across `git rev-list --all`) | 108 commit trees × 661 deny-list terms | **0 hits** |
| Working-tree corpus gate (`tools/check-corpus.ps1`) | Working tree × 661 deny-list terms | **PASS (0 hits)** |
| Secret & local-path patterns on `HEAD` | `C:\Users\…`, `Password=`, GitHub tokens (`gh*_`), NuGet keys (`oy2…`) | **0 leaks** (2 benign literals: UI mockup `C:\Users\…\SimpleReports.Bakery\data` in `doc/sample_bakery_app.md` and `Password = ""` in `spikes/K10_pushdown`) |

**Conclusion:** No proprietary host/corpus files, identifiers, paths, or credentials exist anywhere in the repository history. The repository is clean for public visibility.

---

## 2. CI & NuGet Release Preparation

1. **Hosted CI triggers (AD22 follow-up):** Updated [`.github/workflows/ci.yml`](../../.github/workflows/ci.yml) to trigger automatically on `push` and `pull_request` to `main` (with PR concurrency cancellation) in addition to `workflow_dispatch`.
2. **Release & NuGet workflow:** Added [`.github/workflows/release.yml`](../../.github/workflows/release.yml) triggered on `v*.*.*` tags (or manual dispatch) to build, test, pack, verify `T-HOST-02` (`build.ps1 -Pack -Version …`), authenticate via NuGet Trusted Publishing (OIDC, `NuGet/login@v1` for user `c4711`), publish all 8 `.nupkg` packages to `nuget.org`, and create a GitHub Release with attached packages.
3. **NuGet package metadata:** Added `PackageProjectUrl`, `RepositoryUrl`, `RepositoryType`, `PublishRepositoryUrl`, and `PackageReleaseNotes` in [`Directory.Build.props`](../../Directory.Build.props) alongside `PackageIcon` (`icon.png`) and `PackageReadmeFile` (`README.md`) from WP30.

---

## 3. Owner Cutover Checklist (External Actions)

Because pushing to GitHub, switching repository visibility to public, and publishing to `nuget.org` are irreversible external actions, they remain with the repository owner:

1. **Push `main` and make it the default branch on GitHub:**
   ```powershell
   git push -u origin main
   gh repo edit c4711/simple_reports --default-branch main
   ```
2. **Switch the GitHub repository to public:**
   ```powershell
   gh repo edit c4711/simple_reports --visibility public --accept-visibility-change-consequences
   ```
3. **Configure NuGet publishing & tag the first public release** (replace `1.0.0` with the chosen version):
   - Add your NuGet.org API key as repository secret `NUGET_API_KEY` (`Settings → Secrets and variables → Actions`).
   - Tag and push to trigger `.github/workflows/release.yml`:
     ```powershell
     git tag -a v1.0.0 -m "SimpleReports 1.0.0"
     git push origin v1.0.0
     ```
   - Alternatively, pack locally with `.\build.ps1 -Pack -Version 1.0.0` and push with `dotnet nuget push artifacts\packages\*.nupkg --api-key <KEY> --source https://api.nuget.org/v3/index.json --skip-duplicate`.
