#!/usr/bin/env bash
# 모드 DLL 빌드 + 썬더스토어 업로드용 zip 생성 (dist/Grinner-<버전>.zip)
set -euo pipefail
cd "$(dirname "$0")"

dotnet build Plugin/Grinner/Grinner.csproj -c Release

version=$(python3 -c "import json;print(json.load(open('Thunderstore/manifest.json'))['version_number'])")
rm -rf dist/package
mkdir -p dist/package
cp Thunderstore/manifest.json Thunderstore/icon.png Thunderstore/README.md Thunderstore/CHANGELOG.md dist/package/
cp Plugin/Grinner/bin/Release/netstandard2.1/Grinner.dll dist/package/
rm -f "dist/Grinner-$version.zip"
(cd dist/package && zip -qr "../Grinner-$version.zip" .)
echo "패키지 생성: dist/Grinner-$version.zip"
