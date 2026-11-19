#!/usr/bin/env bash
# K8: evaluate all cases with Crystal under the template defaults (twice, for stability) and with each report option
# and locale switched. Usage: ./run.sh <blank.rpt> <outdir>
set -euo pipefail
cd "$(dirname "$0")"
B="$1"; O="$2"
mkdir -p "$O"
dotnet build K8.Crystal -c Release -v q -nologo >/dev/null
X=K8.Crystal/bin/Release/net48/K8.Crystal.exe
$X "$B" cases.tsv "$O/base1.tsv"
$X "$B" cases.tsv "$O/base2.tsv"
$X "$B" cases.tsv "$O/ci0.tsv" caseInsensitive=0
$X "$B" cases.tsv "$O/nd1.tsv" nullDefault=1
$X "$B" cases.tsv "$O/ond1.tsv" otherNullDefault=1
$X "$B" cases.tsv "$O/todate.tsv" dateTime=ToDate
$X "$B" cases.tsv "$O/enus.tsv" locale=en-US
