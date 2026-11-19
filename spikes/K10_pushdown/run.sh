#!/usr/bin/env bash
# K10: Crystal (formula per row and record selection with its SQL) vs. the planned translator's WHERE on SQL Server,
# for four option sets. Needs the SrK10 database (schema.sql). Usage: ./run.sh <blank.rpt> <outdir>
set -euo pipefail
cd "$(dirname "$0")"
B="$1"; O="$2"; mkdir -p "$O"
sqlcmd -S ".\SQLEXPRESS" -E -b -f 65001 -i schema.sql >/dev/null
dotnet build K10.Crystal -c Release -v q -nologo >/dev/null
X=K10.Crystal/bin/Release/net48/K10.Crystal.exe
$X "$B" cases.tsv "$O/ci1.tsv" caseInsensitive=1 nullDefault=0 dateTime=Keep
$X "$B" cases.tsv "$O/ci0.tsv" caseInsensitive=0 nullDefault=0 dateTime=Keep
$X "$B" cases.tsv "$O/nd1.tsv" caseInsensitive=1 nullDefault=1 dateTime=Keep
$X "$B" cases.tsv "$O/todate.tsv" caseInsensitive=1 nullDefault=0 dateTime=ToDate
