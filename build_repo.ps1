# Windows 용: R.E.P.O. 판 모드 DLL 빌드 + 썬더스토어 업로드용 zip 생성 (dist\JeongmonsterREPO-<버전>.zip)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

dotnet build REPO/JeongmonsterREPO.csproj -c Release

$version = (Get-Content REPO/Thunderstore/manifest.json | ConvertFrom-Json).version_number
Remove-Item -Recurse -Force dist/package_repo -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force dist/package_repo | Out-Null
Copy-Item REPO/Thunderstore/manifest.json, REPO/Thunderstore/icon.png, REPO/Thunderstore/README.md, REPO/Thunderstore/CHANGELOG.md dist/package_repo/
Copy-Item REPO/bin/Release/netstandard2.1/JeongmonsterREPO.dll dist/package_repo/
$zip = "dist/JeongmonsterREPO-$version.zip"
Remove-Item $zip -ErrorAction SilentlyContinue
Compress-Archive -Path dist/package_repo/* -DestinationPath $zip
Write-Host "패키지 생성: $zip"
