#!/usr/bin/env bash
# Puts Runnel's licence and the notices of what it is built from beside the exe.
# Usage: tools/collect-licences.sh <folder> <version>
set -euo pipefail

OUT="$1"
VERSION="$2"
RUNTIME_VERSION="$(sed -nE 's/.*<NativeAotVersion>(.*)<.*/\1/p' Directory.Build.targets)"
RUNTIME="${NUGET_PACKAGES:-$HOME/.nuget/packages}/microsoft.netcore.app.runtime.nativeaot.win-x64/$RUNTIME_VERSION"

cp LICENSE "$OUT/LICENSE.txt"

section() {
  printf '\n\n%s\n%s\n\n' "================================================================================" "$1"
  cat "$2"
}

{
  echo "Runnel $VERSION"
  echo
  echo "Its look follows Desktop Plus, a fork of GitHub Desktop. Runnel is not affiliated with or endorsed by either."
  section "Desktop Plus and GitHub Desktop" tools/desktop-plus-licence.txt
  section ".NET runtime $RUNTIME_VERSION" "$RUNTIME/LICENSE.TXT"
  section "Third-party notices of the .NET runtime" "$RUNTIME/THIRD-PARTY-NOTICES.TXT"
} > "$OUT/THIRD-PARTY-NOTICES.txt"