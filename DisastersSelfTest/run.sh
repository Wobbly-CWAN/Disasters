#!/usr/bin/env bash
# One Disasters self-test run through ModdingToolkit's runner (tools/selftest/run), which refuses while a
# game runs, parks every other plugin, snapshots the copy's saves and config, and puts everything back on any exit.
# Settings come from local.env at the repo root.
# Usage: DisastersSelfTest/run.sh [runner options]   e.g.  --on laptop   or   --on laptop --edition gp --gp-loader fork794 --slot 1
#        (a matrix of Steam builds on the desktop: --matrix)
# Builds the mod and the test for both editions first (against TOOLKIT_PACKAGE and KIT_DIR), then runs the edition's
# builds: net472 for Steam, net6.0 for --edition gp. Any runner option passes through (--help lists them).
set -euo pipefail
repo=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
[ -f "$repo/local.env" ] || { echo "Copy $repo/local.env.example to $repo/local.env and fill it in." >&2; exit 2; }
. "$repo/local.env"
: "${TOOLKIT_REPO:?set TOOLKIT_REPO in local.env}" "${KIT_DIR:?set KIT_DIR in local.env}"
props=(-c Release -nologo -v q -p:KitDir="$KIT_DIR")
[ -n "${TOOLKIT_PACKAGE:-}" ] && props+=(-p:ToolkitPackageVersion="$TOOLKIT_PACKAGE")
[ -n "${NUGET_CONFIG:-}" ] && props+=(-p:RestoreConfigFile="$NUGET_CONFIG")
dotnet build "$repo/Disasters/Disasters.csproj" "${props[@]}"
dotnet build "$repo/DisastersSelfTest/DisastersSelfTest.csproj" "${props[@]}"

tfm=net472; tk=${TK:-}
for a in "$@"; do [ "$a" = gp ] && { tfm=net6.0; tk=${TK_IL2CPP:-}; }; done
args=("$repo/DisastersSelfTest/bin/Release/$tfm/DisastersSelfTest.dll"
      --kit "$KIT_DIR/$tfm/ModdingToolkit.Testing.dll"
      --plugin "Disasters=$repo/Disasters/bin/Release/$tfm/Disasters.dll"
      --timeout "${TIMEOUT:-1500}")
[ -n "$tk" ] && args+=(--tk "$tk")
exec "$TOOLKIT_REPO/tools/selftest/run" "${args[@]}" "$@"
