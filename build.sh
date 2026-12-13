#!/usr/bin/env bash
set -euo pipefail
# Usage: DOTNET=dotnet ./build.sh /path/to/references
# Stated references are installed SMAPI DLLs, not distributed with this source.
here="$(cd "$(dirname "$0")" && pwd)"
refs="$(cd "${1:?Supply reference directory}" && pwd)"
"${DOTNET:-dotnet}" build "$here/src" -c Release "-p:ReferenceDir=$refs" -warnaserror
