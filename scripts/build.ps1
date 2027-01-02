#Requires -Version 7.0
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Set-Location (Split-Path -Parent $PSScriptRoot)
$version = ([xml](Get-Content TellMeFast.csproj -Raw)).Project.PropertyGroup.Version
if ($version -notmatch '^\d{1,4}\.\d{1,4}\.\d{1,4}$') { throw 'Expected a numeric X.Y.Z version.' }
dotnet restore TellMeFast.csproj -r win-x64 --locked-mode -p:TargetPlatformDisplayName=Windows -p:PublishSelfContained=true
if ($LASTEXITCODE) { throw 'Restore failed.' }
dotnet publish TellMeFast.csproj --no-restore -m:1 -c Release -r win-x64 --self-contained true -o artifacts/app -p:TargetPlatformDisplayName=Windows -p:PublishSingleFile=true -p:EnableSingleFileAnalyzer=false -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None
if ($LASTEXITCODE) { throw 'Publish failed.' }

New-Item -ItemType Directory -Force artifacts/dist,artifacts/app/licenses,artifacts/test/obj | Out-Null
Copy-Item -LiteralPath 'NAudio-LICENSE.txt','Markdig-LICENSE.txt','Vendor/THIRD-PARTY-NOTICES.md' -Destination artifacts/app/licenses
Copy-Item 'Vendor/licenses/*.txt' artifacts/app/licenses
$exe = (Resolve-Path artifacts/app/TellMeFast.exe).Path
$test = Start-Process -FilePath $exe -ArgumentList '--test ui quiet' -WorkingDirectory (Resolve-Path artifacts/test).Path -WindowStyle Hidden -PassThru -Wait -RedirectStandardOutput artifacts/test/checks.log -RedirectStandardError artifacts/test/errors.log
Get-Content artifacts/test/checks.log,artifacts/test/errors.log
if ($test.ExitCode -ne 0) { throw 'Offline tests failed.' }
$portable = "artifacts/dist/TellMeFast-$version-Portable-x64.zip"
Compress-Archive -Path $exe,artifacts/app/licenses -DestinationPath $portable -Force
ISCC.exe /Q "/DAppVersion=$version" installer/TellMeFast.iss
if ($LASTEXITCODE) { throw 'Installer compilation failed.' }
$setup = "artifacts/dist/TellMeFast-$version-Setup-x64.exe"
Get-FileHash -Algorithm SHA256 -LiteralPath $portable,$setup | ForEach-Object {
    $_.Hash.ToLowerInvariant() + '  ' + (Split-Path $_.Path -Leaf)
} | Set-Content artifacts/dist/SHA256SUMS.txt -Encoding ascii
