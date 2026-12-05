$ErrorActionPreference = "Stop"
$ProjectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$OutDir = Join-Path $ProjectRoot "dist\SingleFile"
$StageDir = Join-Path $ProjectRoot "dist\MauiPublishStage"

# Data aplankas (TaskGraber.mdb, Markdown eksportai) laikomas šalia exe — jo netriname
if (Test-Path $OutDir) {
    Get-ChildItem -Force $OutDir | Where-Object { $_.Name -ne "Data" } | Remove-Item -Recurse -Force
}
if (Test-Path $StageDir) { Remove-Item -Recurse -Force $StageDir }

Write-Host "=== 1/2: Vykdomi xUnit DDD testai ===" -ForegroundColor Cyan
dotnet test "$ProjectRoot\tests\TaskGraber.Tests\TaskGraber.Tests.csproj" -c Release
if ($LASTEXITCODE -ne 0) { throw "Testai nepraėjo (exit $LASTEXITCODE) — exe nesurenkamas." }

Write-Host "=== 2/2: Generuojamas vienas savarankiškas TaskGraber.exe failas (Self-Contained Single-File) ===" -ForegroundColor Cyan
dotnet publish "$ProjectRoot\src\TaskGraber.Maui\TaskGraber.csproj" `
    -c Release `
    -f net10.0-windows10.0.19041.0 `
    -p:RuntimeIdentifierOverride=win-x64 `
    -p:WindowsPackageType=None `
    -p:WindowsAppSDKSelfContained=true `
    -p:SelfContained=true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:IncludeAllContentForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $OutDir
if ($LASTEXITCODE -ne 0) { throw "dotnet publish nepavyko (exit $LASTEXITCODE)." }

$exeFile = Get-Item (Join-Path $OutDir "TaskGraber.exe")
Write-Host "`nPARUOŠTA! Vienas savarankiškas vykdomasis failas:" -ForegroundColor Green
Write-Host " -> $($exeFile.FullName) ($([Math]::Round($exeFile.Length / 1MB, 2)) MB)" -ForegroundColor Green
