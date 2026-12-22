#!/usr/bin/env bash
# FileTagger: add and remove tags in file names.
# Copyright (C) 2026 Craig
# SPDX-License-Identifier: GPL-3.0-or-later
# Additional permission under GPLv3 section 7: see LICENSE-EXCEPTION.
#
# Runs the tests, then builds a self-contained FileTagger for each platform into dist/:
#   dist/windows/FileTagger.exe      Windows 10/11, x64
#   dist/linux/FileTagger            Linux, x64 (needs GTK 3, present on most desktops)
#   dist/mac-arm64/FileTagger.app    macOS, Apple Silicon
#   dist/mac-x64/FileTagger.app      macOS, Intel
# "Self-contained" means each one carries its own .NET runtime: nothing else to install.
# Pass platform names to build only some: ./build.sh linux windows
set -euo pipefail
cd "$(dirname "$0")"

targets=("${@:-windows linux mac}")
targets=(${targets[*]})

dotnet test tests/FileTagger.Core.Tests

# Options shared by every build: one file, compressed, no debug symbols.
single=(-c Release --self-contained -p:PublishSingleFile=true
        -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none)

# Empties a dist folder without deleting the folder itself, so a terminal sitting in it keeps working.
clean() { mkdir -p "$1" && find "$1" -mindepth 1 -delete; }

for t in "${targets[@]}"; do
  case "$t" in
    windows)
      clean dist/windows
      dotnet publish src/FileTagger.Windows -r win-x64 "${single[@]}" -o dist/windows ;;
    linux)
      clean dist/linux
      dotnet publish src/FileTagger.Linux -r linux-x64 "${single[@]}" -o dist/linux ;;
    mac)
      # Eto builds a .app bundle. Single-file doesn't apply inside a bundle.
      for rid in osx-arm64 osx-x64; do
        out="dist/mac-${rid#osx-}"
        tmp="$(mktemp -d)"
        clean "$out"
        dotnet publish src/FileTagger.Mac -c Release -r "$rid" --self-contained -p:DebugType=none -o "$tmp"
        mv "$tmp/FileTagger.app" "$out/" && rm -rf "$tmp"
      done ;;
    *) echo "unknown platform: $t" >&2; exit 1 ;;
  esac
done

echo
find dist -maxdepth 2 \( -name 'FileTagger' -o -name 'FileTagger.exe' -o -name 'FileTagger.app' \) -exec du -sh {} \;
