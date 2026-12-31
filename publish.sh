#!/usr/bin/env bash
# Tests, publishes the Native AOT exe, checks its budgets and packs the installer.
#
# Usage: ./publish.sh --version 1.0.0 [--skip-tests]
#
# Output: artifacts/releases/Runnel-win-Setup.exe (and what Velopack puts beside it).
# Installed copies read releases.win.json from the latest GitHub release and take the .nupkg from there, so both have to be published.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")"

VERSION=""
SKIP_TESTS="false"
while [[ $# -gt 0 ]]; do
  case "$1" in
    --version) VERSION="${2:-}"; shift 2 ;;
    --skip-tests) SKIP_TESTS="true"; shift ;;
    *) echo "Unknown argument: $1" >&2; exit 2 ;;
  esac
done
[[ "$VERSION" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] || { echo "--version X.Y.Z is required" >&2; exit 2; }

PUBLISH="artifacts/publish"
RELEASES="artifacts/releases"

# The AOT linker step finds MSVC through vswhere, which only Visual Studio's own prompt has on PATH.
export PATH="$PATH:$(cygpath -u "$(printenv 'ProgramFiles(x86)')")/Microsoft Visual Studio/Installer"

if [[ "$SKIP_TESTS" != "true" ]]; then
  dotnet build Runnel.slnx -nologo -v q
  dotnet test tests/Runnel.Tests --no-build -nologo
  dotnet test tests/Runnel.Integration.Tests --no-build -nologo
fi

rm -rf "$PUBLISH" "$RELEASES" # a failed run must not leave an old exe to be measured or released
dotnet publish src/Runnel -c Release -r win-x64 -p:Version="$VERSION" -o "$PUBLISH" -nologo -v q
rm -f "$PUBLISH"/*.pdb
tools/collect-licences.sh "$PUBLISH" "$VERSION"

if [[ "$SKIP_TESTS" != "true" ]]; then
  dotnet test tests/Runnel.Perf.Tests -c Release -nologo --filter TestCategory=Footprint --logger "console;verbosity=normal"
fi

dotnet tool restore >/dev/null
# packId is what Velopack recognises an installed copy by: another one would install beside it instead of replacing it.
dotnet vpk pack --packId Runnel --packTitle Runnel --packVersion "$VERSION" --packDir "$PUBLISH" \
  --mainExe Runnel.exe --channel win --icon assets/icon.ico --shortcuts StartMenuRoot -o "$RELEASES"

echo "Done: $RELEASES/Runnel-win-Setup.exe ($VERSION)"