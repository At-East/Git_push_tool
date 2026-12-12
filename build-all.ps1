$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$release = Join-Path $root "release"
$project = Join-Path $root "GitPushTool.Wpf.csproj"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Host "未找到 dotnet，请先安装 .NET 9 SDK。" -ForegroundColor Red
    exit 1
}

$env:DOTNET_CLI_HOME = Join-Path $root ".build\dotnet-home"
$env:NUGET_PACKAGES = Join-Path $root ".build\nuget-packages"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
$env:MSBUILDDISABLENODEREUSE = "1"
New-Item -ItemType Directory -Force -Path $env:DOTNET_CLI_HOME, $env:NUGET_PACKAGES | Out-Null

if (Test-Path $release) {
    Remove-Item $release -Recurse -Force
}

Write-Host "正在编译并发布到 release ..." -ForegroundColor Cyan
dotnet publish $project `
    -c Release `
    -r win-x64 `
    --self-contained false `
    -p:PublishSingleFile=false `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $release `
    --nologo

if ($LASTEXITCODE -ne 0) {
    Write-Host "编译失败。" -ForegroundColor Red
    exit $LASTEXITCODE
}

Write-Host ""
Write-Host "编译完成：" -ForegroundColor Green
Get-ChildItem $release | Select-Object Name, @{ Name = "大小"; Expression = { "{0:N1} KB" -f ($_.Length / 1KB) } } | Format-Table -AutoSize
Write-Host "运行：$release\GitPushTool.exe"
Write-Host "目标机器需要 .NET 9 Desktop Runtime。"
