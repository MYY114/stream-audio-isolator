[CmdletBinding()]
param(
    [ValidateSet("Release", "Debug")]
    [string]$Configuration = "Release",

    # 产物体积优先：依赖系统里的 .NET 8 Desktop Runtime
    [switch]$FrameworkDependent,

    # 顺带编译安装包并打便携 zip（需要 Inno Setup 6）
    [switch]$Installer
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

if ($Installer) {
    $iss = Join-Path $root "installer\StreamAudioIsolator.iss"
    if (-not (Test-Path -LiteralPath $iss)) {
        throw "找不到安装脚本：$iss"
    }

    $iscc = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
    if (-not $iscc) {
        $candidates = @(
            (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
            (Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe"),
            (Join-Path $env:ProgramFiles "Inno Setup 6\ISCC.exe")
        )
        $iscc = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    }
    if (-not $iscc) {
        throw "未找到 ISCC.exe，请先安装 Inno Setup 6：https://jrsoftware.org/isinfo.php"
    }

    $version = (Select-String -LiteralPath $iss -Pattern '#define MyAppVersion "([\d.]+)"').Matches[0].Groups[1].Value
    if (-not $version) { throw "无法从 iss 读取版本号" }

    Write-Host ""
    Write-Host "正在编译安装包（$version）..." -ForegroundColor Cyan
    & $iscc $iss /Q
    if ($LASTEXITCODE -ne 0) {
        throw "ISCC 编译失败，退出码 $LASTEXITCODE"
    }

    $zipName = "StreamAudioIsolator-$version-win-x64.zip"
    $zipPath = Join-Path $outDir $zipName
    if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
    Compress-Archive -LiteralPath @(
        (Join-Path $outDir "StreamAudioIsolator.exe"),
        (Join-Path $root "README.md"),
        (Join-Path $root "LICENSE")
    ) -DestinationPath $zipPath -CompressionLevel Optimal

    Write-Host "安装包与便携包已生成。" -ForegroundColor Green
}

Get-ChildItem -LiteralPath $outDir -File |
    Sort-Object Length -Descending |
    Select-Object Name, @{ Name = "大小(MB)"; Expression = { [math]::Round($_.Length / 1MB, 2) } }
