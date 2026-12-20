param(
    [string]$Version = "1.0.0",
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$name = "SentenceGym-$Version-$Runtime-portable"
$out = Join-Path $root "dist\$name"
$zip = "$out.zip"

if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }

$dotnet = (Get-Command dotnet -ErrorAction Stop).Source
& $dotnet publish (Join-Path $root "SentenceGym.csproj") `
    -c Release -r $Runtime --self-contained true `
    -p:DebugType=None -p:DebugSymbols=false `
    -o $out

# 只保留中文（简体）卫星资源，减少无意义的语言包体积。
$keep = @("zh-Hans")
Get-ChildItem -LiteralPath $out -Directory | Where-Object {
    $keep -notcontains $_.Name -and
    $_.Name -match '^(cs|de|es|fr|it|ja|ko|pl|pt-BR|ru|tr|zh-Hant)$'
} | Remove-Item -Recurse -Force

# 便携标记：程序在同目录的 data 下读写，删掉此文件即回到 LOCALAPPDATA 模式。
Set-Content -LiteralPath (Join-Path $out "portable.flag") -Value "portable" -Encoding utf8NoBOM
Copy-Item -LiteralPath (Join-Path $root "packaging\PORTABLE-README.txt") `
    -Destination (Join-Path $out "使用说明.txt") -Force

if (Test-Path -LiteralPath (Join-Path $out "data")) {
    throw "发布目录里混入了 data 个人数据，拒绝打包。"
}

$sevenZip = "C:\Program Files\7-Zip\7z.exe"
if (Test-Path -LiteralPath $sevenZip) {
    Push-Location $out
    try {
        & $sevenZip a -tzip -mx=9 -mm=Deflate $zip ".\*" | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "7-Zip 打包失败，退出码 $LASTEXITCODE。" }
    }
    finally {
        Pop-Location
    }
}
else {
    Compress-Archive -Path (Join-Path $out "*") -DestinationPath $zip -CompressionLevel Optimal
}

# 7-Zip 对中文文件名的处理不稳定；最后用 .NET 补一次中文说明，保证 Windows 解压能看到。
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::Open($zip, [System.IO.Compression.ZipArchiveMode]::Update)
try {
    # 7-Zip 有时会把同一份中文说明写成 CP437 乱码条目，和下面补的 UTF-8 条目并存。
    # 先清掉乱码文本条目，避免解压后出现两个「使用说明.txt」。
    $junkEntries = @($archive.Entries |
        Where-Object { $_.FullName -match '(?i)\.txt$' -and $_.FullName -ne '使用说明.txt' })
    foreach ($entry in $junkEntries) { $entry.Delete() }
    if (-not ($archive.Entries | Where-Object { $_.FullName -eq "使用说明.txt" })) {
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, (Join-Path $out "使用说明.txt"), "使用说明.txt", [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
}
finally {
    $archive.Dispose()
}

$file = Get-Item -LiteralPath $zip
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
$checksum = Join-Path (Split-Path -Parent $out) "SHA256.txt"
Set-Content -LiteralPath $checksum -Value "$hash  $($file.Name)" -Encoding utf8NoBOM

Write-Output "PORTABLE=$($file.FullName)"
Write-Output "SIZE_MB=$([math]::Round($file.Length / 1MB, 1))"
Write-Output "SHA256=$hash"

