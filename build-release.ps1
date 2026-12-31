param(
    [switch]$SelfContained
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$proj = Join-Path $root 'src\LC2ModManager\LC2ModManager.csproj'
$tests = Join-Path $root 'tests\LC2ModManager.Tests\LC2ModManager.Tests.csproj'
$publishDir = Join-Path $root 'publish'
$releaseDir = Join-Path $root 'release'

# Read version from .csproj
[xml]$csproj = Get-Content -LiteralPath $proj -Raw
$version = $csproj.Project.PropertyGroup.Version
if ([string]::IsNullOrWhiteSpace($version)) { $version = '2.7.1' }

Write-Host "=== LC2 Mod Manager v$version Release Builder ===" -ForegroundColor Cyan

Write-Host "`n[1/3] Running unit tests..." -ForegroundColor Yellow
dotnet run --project $tests
if ($LASTEXITCODE -ne 0) { throw "Unit tests failed (exit $LASTEXITCODE)." }

Write-Host "`n[2/3] Publishing Release (SelfContained=$SelfContained)..." -ForegroundColor Yellow
$scArg = if ($SelfContained) { 'true' } else { 'false' }
$pubArgs = @(
    'publish', $proj,
    '-c', 'Release',
    '-r', 'win-x64',
    '--self-contained', $scArg,
    '-p:PublishSingleFile=true',
    '-o', $publishDir
)
if ($SelfContained) {
    $pubArgs += '-p:IncludeNativeLibrariesForSelfExtract=true'
}
dotnet @pubArgs
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed (exit $LASTEXITCODE)." }

Write-Host "`n[3/3] Creating release zip..." -ForegroundColor Yellow
New-Item -ItemType Directory -Force -Path $releaseDir | Out-Null
$suffix = if ($SelfContained) { 'standalone' } else { 'win-x64' }
$zipName = "LC2ModManager-v$version-$suffix.zip"
$zipPath = Join-Path $releaseDir $zipName
$stageDir = Join-Path $env:TEMP ("LC2MM_stage_" + [Guid]::NewGuid().ToString('N'))

try {
    New-Item -ItemType Directory -Force -Path $stageDir | Out-Null
    Copy-Item -LiteralPath (Join-Path $publishDir 'LC2ModManager.exe') -Destination $stageDir
    foreach ($doc in @('README.md', 'LICENSE', 'THIRD_PARTY_NOTICES.md')) {
        $docPath = Join-Path $root $doc
        if (Test-Path -LiteralPath $docPath) {
            Copy-Item -LiteralPath $docPath -Destination $stageDir
        }
    }

    if (Test-Path -LiteralPath $zipPath) {
        Add-Type -AssemblyName Microsoft.VisualBasic
        [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteFile($zipPath, 'OnlyErrorDialogs', 'SendToRecycleBin')
    }

    Compress-Archive -Path (Join-Path $stageDir '*') -DestinationPath $zipPath -CompressionLevel Optimal
    $sizeMb = [Math]::Round((Get-Item -LiteralPath $zipPath).Length / 1MB, 2)
    Write-Host "`nDone! Package created: $zipPath ($sizeMb MB)" -ForegroundColor Green
}
finally {
    if (Test-Path -LiteralPath $stageDir) {
        Add-Type -AssemblyName Microsoft.VisualBasic
        try {
            [Microsoft.VisualBasic.FileIO.FileSystem]::DeleteDirectory($stageDir, 'OnlyErrorDialogs', 'SendToRecycleBin')
        } catch {
            Write-Warning "Temporary staging directory retained at: $stageDir"
        }
    }
}
