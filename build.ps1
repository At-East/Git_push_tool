$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

# Keep build caches inside the project so the build never needs to write to the user profile.
$env:DOTNET_CLI_HOME = Join-Path $root ".build\dotnet-home"
$env:NUGET_PACKAGES = Join-Path $root ".build\nuget-packages"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
$env:MSBUILDDISABLENODEREUSE = "1"
New-Item -ItemType Directory -Force -Path $env:DOTNET_CLI_HOME, $env:NUGET_PACKAGES | Out-Null

if (Test-Path (Join-Path $root "dist")) {
    Remove-Item (Join-Path $root "dist") -Recurse -Force
}

$wpfProject = Join-Path (Split-Path $root -Parent) "git-push-tool-wpf\GitPushTool.Wpf.csproj"
Write-Host "Publishing GitPushTool WPF (win-x64, framework-dependent)..." -ForegroundColor Cyan
dotnet publish $wpfProject `
    -c Release `
    -r win-x64 `
    --self-contained false `
    -p:PublishSingleFile=false `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o dist `
    --nologo

if ($LASTEXITCODE -ne 0) {
    Write-Host "Publish failed." -ForegroundColor Red
    exit $LASTEXITCODE
}

Write-Host ""
Write-Host "Publish completed:" -ForegroundColor Green
Get-ChildItem dist | Select-Object Name, @{ Name = "Size"; Expression = { "{0:N1} KB" -f ($_.Length / 1KB) } } | Format-Table -AutoSize
Write-Host "Run: $root\dist\GitPushTool.exe"
Write-Host "The target machine needs the .NET 9 Desktop Runtime."
