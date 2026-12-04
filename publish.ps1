# Publishes RibbonWin as a framework-dependent single-file exe into .\dist
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = 'C:\Program Files\dotnet\dotnet.exe' }
if (-not (Test-Path -LiteralPath $dotnet)) { throw "dotnet not found on PATH or at $dotnet. Install the .NET 10 SDK." }

& $dotnet publish src/RibbonWin -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

$exe = Join-Path $PSScriptRoot 'dist\RibbonWin.exe'
if (-not (Test-Path -LiteralPath $exe)) { throw "Publish finished but $exe is missing." }
Write-Host "Published: $exe"
