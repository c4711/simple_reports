#!/usr/bin/env bash
# K1: render the test document on net48 (x86) and net8, twice each, with and without compression,
# and in parallel with two font folders. Usage: ./run.sh <outdir>   (outdir must not exist)
set -euo pipefail
cd "$(dirname "$0")"
O="$1"
[ -e "$O" ] && { echo "$O exists"; exit 1; }
R=K1.Render/bin/Release
F="$(cd ../../fonts && pwd)"
dotnet build K1.Render -c Release -v q -nologo >/dev/null
mkdir -p "$O/fontsB"
# font folder B: Liberation Serif files under the Liberation Sans names (a "different" Sans)
for s in Regular Bold Italic BoldItalic; do cp "$F/LiberationSerif-$s.ttf" "$O/fontsB/LiberationSans-$s.ttf"; done
cp "$F/LiberationSerif-Regular.ttf" "$O/fontsB/"
$R/net48/K1.Render.exe make-assets "$O/assets"
for i in 1 2; do
  $R/net48/K1.Render.exe render "$O/net48_run$i.pdf" "$F" "$O/assets"
  dotnet $R/net8.0/K1.Render.dll render "$O/net8_run$i.pdf" "$F" "$O/assets"
  K1_NOCOMPRESS=1 $R/net48/K1.Render.exe render "$O/nc48_run$i.pdf" "$F" "$O/assets"
  K1_NOCOMPRESS=1 dotnet $R/net8.0/K1.Render.dll render "$O/nc8_run$i.pdf" "$F" "$O/assets"
done
$R/net48/K1.Render.exe parallel "$O/par48" "$F" "$O/fontsB" "$O/assets" 10
dotnet $R/net8.0/K1.Render.dll parallel "$O/par8" "$F" "$O/fontsB" "$O/assets" 10
md5sum "$O"/*.pdf
for d in par48 par8; do
  echo "$d distinct hashes: A=$(md5sum "$O/$d"/A*.pdf | awk '{print $1}' | sort -u | wc -l) B=$(md5sum "$O/$d"/B*.pdf | awk '{print $1}' | sort -u | wc -l)"
done
