#!/usr/bin/env bash
# K9: dump formatting/parsing/casing/collation results on net48 x86, net8 (NLS), net10 (NLS, by roll-forward)
# and net8 with ICU as a contrast, then compare each against net48. Usage: ./run.sh <outdir>
set -euo pipefail
cd "$(dirname "$0")"
O="$1"
[ -e "$O" ] && { echo "$O exists"; exit 1; }
mkdir -p "$O"
B=K9.Culture/bin/Release
dotnet build K9.Culture -c Release -v q -nologo >/dev/null
# ICU contrast: same build, UseNls switched off in the runtimeconfig
cp -r $B/net8.0 "$O/icu"
sed -i 's/"System.Globalization.UseNls": true/"System.Globalization.UseNls": false/' "$O/icu/K9.Culture.runtimeconfig.json"
grep -q '"System.Globalization.UseNls": false' "$O/icu/K9.Culture.runtimeconfig.json"
$B/net48/K9.Culture.exe dump "$O/net48.tsv"
dotnet $B/net8.0/K9.Culture.dll dump "$O/net8_nls.tsv"
DOTNET_ROLL_FORWARD=LatestMajor dotnet $B/net8.0/K9.Culture.dll dump "$O/net10_nls.tsv"
dotnet "$O/icu/K9.Culture.dll" dump "$O/net8_icu.tsv"
DOTNET_ROLL_FORWARD=LatestMajor dotnet "$O/icu/K9.Culture.dll" dump "$O/net10_icu.tsv"
wc -l "$O"/*.tsv
for r in net8_nls net10_nls net8_icu net10_icu; do
  echo "== net48 vs $r"
  $B/net48/K9.Culture.exe compare "$O/net48.tsv" "$O/$r.tsv" 4 > "$O/cmp_$r.txt" || true
  head -60 "$O/cmp_$r.txt"
done
