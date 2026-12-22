#!/usr/bin/env bash
# Runs the tests, then builds dist/FileTagger.exe (self-contained, single file, win-x64).
set -euo pipefail
cd "$(dirname "$0")"
dotnet test tests/FileTagger.Core.Tests
dotnet publish src/FileTagger -c Release -r win-x64 --self-contained \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist
ls -lh dist/FileTagger.exe
