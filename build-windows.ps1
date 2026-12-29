# NetPulse - Windows Tek Dosya (.exe) Build Scripti
$ErrorActionPreference = "Stop"

$ProjectDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$OutDir = Join-Path $ProjectDir "dist\windows-x64"

Write-Host "NetPulse Windows (.exe) derleniyor..." -ForegroundColor Cyan

dotnet publish (Join-Path $ProjectDir "NetPulse.csproj") `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -o $OutDir

Write-Host "`nTamamlandi! Executable konumu:" -ForegroundColor Green
Write-Host (Join-Path $OutDir "NetPulse.exe") -ForegroundColor Yellow
