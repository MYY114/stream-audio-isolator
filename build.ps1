[CmdletBinding()]
param(
    [ValidateSet("Release", "Debug")]
    [string]$Configuration = "Release",

    # 产物体积优先：依赖系统里的 .NET 8 Desktop Runtime
    [switch]$FrameworkDependent
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $root "src\StreamAudioIsolator\StreamAudioIsolator.csproj"
$outDir = Join-Path $root "dist"

if (-not (Test-Path $project)) {
    throw "找不到项目文件：$project"
}

if (Test-Path $outDir) {
    Remove-Item $outDir -Recurse -Force
}

$publishArgs = @(
    "publish", $project,
    "-c", $Configuration,
    "-r", "win-x64",
    "-o", $outDir,
    "-p:PublishSingleFile=true",
    "-p:IncludeNativeLibrariesForSelfExtract=true",
    "-p:EnableCompressionInSingleFile=true",
    "-p:DebugType=none"
)

if ($FrameworkDependent) {
    $publishArgs += "-p:SelfContained=false"
}
else {
    $publishArgs += "-p:SelfContained=true"
}

Write-Host "正在构建 $Configuration ..." -ForegroundColor Cyan
& dotnet @publishArgs

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish 失败，退出码 $LASTEXITCODE"
}

Write-Host ""
Write-Host "构建完成，产物在：$outDir" -ForegroundColor Green
Get-ChildItem -LiteralPath $outDir -File |
    Sort-Object Length -Descending |
    Select-Object Name, @{ Name = "大小(MB)"; Expression = { [math]::Round($_.Length / 1MB, 2) } }
