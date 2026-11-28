# Windows 용: 모드 DLL 빌드 + 썬더스토어 업로드용 zip 생성 (dist\Grinner-<버전>.zip)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

dotnet build Plugin/Grinner/Grinner.csproj -c Release

$version = (Get-Content Thunderstore/manifest.json | ConvertFrom-Json).version_number
Remove-Item -Recurse -Force dist/package -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force dist/package | Out-Null
Copy-Item Thunderstore/manifest.json, Thunderstore/icon.png, Thunderstore/README.md, Thunderstore/CHANGELOG.md dist/package/
Copy-Item Plugin/Grinner/bin/Release/netstandard2.1/Grinner.dll dist/package/
$zip = "dist/Grinner-$version.zip"
Remove-Item $zip -ErrorAction SilentlyContinue
Compress-Archive -Path dist/package/* -DestinationPath $zip
Write-Host "패키지 생성: $zip"
