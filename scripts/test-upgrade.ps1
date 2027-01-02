#Requires -Version 7.0
# This test installs the newly built Setup on a fresh, disposable runner only.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'Only run upgrade tests in a disposable GitHub-hosted Windows job.'
}
Set-Location (Split-Path -Parent $PSScriptRoot)
$version = ([xml](Get-Content TellMeFast.csproj -Raw)).Project.PropertyGroup.Version
$expected = (Get-FileHash artifacts/app/TellMeFast.exe).Hash
dotnet publish TellMeFast.csproj --no-restore -m:1 -c Release -r win-x64 --self-contained true -o artifacts/fixture -p:TargetPlatformDisplayName=Windows -p:PublishSingleFile=true -p:EnableSingleFileAnalyzer=false -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:Version=0.0.1 -p:DefineConstants=CI_UPDATE_TEST
if ($LASTEXITCODE) { throw 'Fixture build failed.' }

foreach ($variant in 'Portable-x64.zip','Setup-x64.exe') {
    $package = (Resolve-Path "artifacts/dist/TellMeFast-$version-$variant").Path
    $dir = (New-Item -ItemType Directory -Path (Join-Path $env:RUNNER_TEMP "upgrade $variant $([guid]::NewGuid())")).FullName
    $app = Join-Path $dir 'TellMeFast.exe'
    Copy-Item artifacts/fixture/TellMeFast.exe $app
    if ((Get-FileHash $app).Hash -eq $expected) { throw 'Old and new binaries must differ.' }
    $start = [Diagnostics.ProcessStartInfo]::new($app)
    $start.UseShellExecute = $false
    $start.ArgumentList.Add('--upgrade-fixture')
    $start.ArgumentList.Add($package)
    $start.ArgumentList.Add($version)
    $parent = [Diagnostics.Process]::Start($start)
    if (!$parent.WaitForExit(90000) -or $parent.ExitCode -ne 0) { throw "Handoff failed for $variant." }
    $deadline = [DateTime]::UtcNow.AddSeconds(100)
    do {
        Start-Sleep -Seconds 1
        $running = Get-Process -Name TellMeFast -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $app }
    } until ($running -or [DateTime]::UtcNow -gt $deadline)
    if (!$running -or (Get-FileHash $app).Hash -ne $expected) { throw "Update or restart failed for $variant." }
    Start-Sleep -Seconds 3
    if ($running.HasExited) { throw "Updated process exited for $variant." }
    if ($variant -like 'Setup*' -and (Get-ItemPropertyValue 'HKCU:\Software\Tor-del\TellMeFast' InstallPath) -ne $dir) {
        throw 'Setup did not register the installation directory.'
    }
    if ($variant -like 'Setup*') {
        if ((Get-ItemPropertyValue 'HKCU:\Software\Tor-del\TellMeFast' InstallLanguage) -ne 'english') {
            throw 'Setup did not record the language selected by the English update fixture.'
        }
        Write-Host "Inno Setup language handoff OK"
    }
    $running.Kill()
    $running.WaitForExit()
    Write-Host "Upgrade and restart OK for $variant"
}
