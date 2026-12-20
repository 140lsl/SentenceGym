param()

$ErrorActionPreference = "Stop"

$project = "E:\tool\SentenceGym"
$exe = Join-Path $project "bin\Debug\net9.0-windows\SentenceGym.exe"
$artifactRoot = Join-Path $project "artifacts\smoke"
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$runDir = Join-Path $artifactRoot ("run-" + $stamp)
$dataDir = Join-Path $runDir "data"

if (-not (Test-Path -LiteralPath $exe)) {
    throw "找不到可执行文件：$exe。先运行 dotnet build -c Debug。"
}

New-Item -ItemType Directory -Path $runDir -Force | Out-Null
New-Item -ItemType Directory -Path $dataDir -Force | Out-Null

# 只把测试进程指向临时数据目录，绝不碰 %LOCALAPPDATA%\SentenceGym。
$env:SENTENCEGYM_DATA_DIR = $dataDir
$env:SENTENCEGYM_SMOKE_OUT = $runDir

Write-Host "启动 SentenceGym 冒烟测试..."
Write-Host "测试数据：$dataDir"
Write-Host "输出目录：$runDir"

$process = Start-Process -FilePath $exe -ArgumentList "smoke" -PassThru -Wait
$exitCode = $process.ExitCode

$report = Join-Path $runDir "report.md"
if (Test-Path -LiteralPath $report) {
    Write-Host ""
    Get-Content -LiteralPath $report -Encoding UTF8
}
else {
    Write-Host "没有生成 report.md，退出码：$exitCode" -ForegroundColor Red
    $log = Join-Path $runDir "run.log"
    if (Test-Path -LiteralPath $log) {
        Write-Host ""
        Get-Content -LiteralPath $log -Encoding UTF8
    }
}

exit $exitCode
