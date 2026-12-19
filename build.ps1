$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$version = '1.3.0'
$stage = Join-Path $root "build\YandexMusicMod-v$version"
$dist = Join-Path $root 'dist'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path -LiteralPath $csc)) {
    throw "csc.exe not found: $csc"
}
if (Test-Path -LiteralPath $stage) {
    Remove-Item -LiteralPath $stage -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $stage | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $stage 'backgrounds') | Out-Null
New-Item -ItemType Directory -Force -Path $dist | Out-Null

& $csc /nologo /codepage:65001 /target:exe /platform:anycpu /optimize+ "/out:$stage\YandexMusicMod.exe" /r:System.Web.Extensions.dll /r:System.Core.dll "$root\src\YandexMusicMod.cs"
if ($LASTEXITCODE -ne 0) {
    throw "C# compilation failed"
}

Copy-Item -LiteralPath "$root\src\runtime.js" -Destination $stage -Force
Copy-Item -LiteralPath "$root\src\ui.js" -Destination $stage -Force
Copy-Item -LiteralPath "$root\src\ui.css" -Destination $stage -Force
Copy-Item -LiteralPath "$root\package\config.json" -Destination $stage -Force
Copy-Item -LiteralPath "$root\package\README.txt" -Destination $stage -Force
Copy-Item -LiteralPath "$root\package\backgrounds\default.jpg" -Destination (Join-Path $stage 'backgrounds') -Force
$topBat = Get-ChildItem -LiteralPath (Join-Path $root 'package') -Filter '*.bat' | Select-Object -First 1
if ($topBat) {
    Copy-Item -LiteralPath $topBat.FullName -Destination $stage -Force
} else {
    throw "Top-level .bat file not found in package directory"
}

$zip = Join-Path $dist "YandexMusicMod-v$version.zip"
if (Test-Path -LiteralPath $zip) {
    Remove-Item -LiteralPath $zip -Force
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $true)
Write-Host "Built: $zip"
