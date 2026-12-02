#!/usr/bin/env bash
# R.E.P.O. 판 모드 DLL 빌드 + 썬더스토어 업로드용 zip 생성 (dist/JeongmonsterREPO-<버전>.zip)
set -euo pipefail
cd "$(dirname "$0")"

dotnet build REPO/JeongmonsterREPO.csproj -c Release

version=$(python3 -c "import json;print(json.load(open('REPO/Thunderstore/manifest.json'))['version_number'])")
rm -rf dist/package_repo
mkdir -p dist/package_repo
cp REPO/Thunderstore/manifest.json REPO/Thunderstore/icon.png REPO/Thunderstore/README.md REPO/Thunderstore/CHANGELOG.md dist/package_repo/
cp REPO/bin/Release/netstandard2.1/JeongmonsterREPO.dll dist/package_repo/
rm -f "dist/JeongmonsterREPO-$version.zip"
(cd dist/package_repo && zip -qr "../JeongmonsterREPO-$version.zip" .)
echo "패키지 생성: dist/JeongmonsterREPO-$version.zip"
