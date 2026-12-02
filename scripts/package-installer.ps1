<#
.SYNOPSIS
    Builds a self-contained x64 publish of MiHomeWin and packages it as an Inno Setup (.exe) installer with SHA256 checksum.

.EXAMPLE
    .\scripts\package-installer.ps1
    .\scripts\package-installer.ps1 -Version 1.2.0 -SkipTests
#>
[CmdletBinding()]
param(
    [string]$Version = "",
    [string]$Configuration = "Release",
    [string]$GitHubRepository = "",
    [string]$PublishDir = "",
    [string]$OutputDir = "",
    [string]$InnoSetupPath = "",
    [switch]$SkipTests,
    [switch]$SkipRestore,
    [switch]$SkipInstaller,
    [switch]$SingleProcBuild
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$appProj = Join-Path $repoRoot "src\MiHomeWin.App\MiHomeWin.App.csproj"
$protocolTestsProj = Join-Path $repoRoot "tests\MiHomeWin.Protocol.Tests\MiHomeWin.Protocol.Tests.csproj"
$coreTestsProj = Join-Path $repoRoot "tests\MiHomeWin.Core.Tests\MiHomeWin.Core.Tests.csproj"
$issPath = Join-Path $repoRoot "installer\MiHomeWin.iss"

if ([string]::IsNullOrWhiteSpace($PublishDir)) {
    $PublishDir = Join-Path $repoRoot "publish\win-x64"
}
if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $repoRoot "artifacts\installer"
}

function Resolve-AppVersion([string]$requestedVersion, [string]$csprojPath) {
    $raw = $requestedVersion.Trim()
    if ([string]::IsNullOrWhiteSpace($raw)) {
        [xml]$xml = Get-Content -Path $csprojPath -Raw
        $verNode = $xml.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -First 1
        $raw = if ($verNode) { $verNode.Trim() } else { "1.0.0" }
    }

    if ($raw.StartsWith("v") -or $raw.StartsWith("V")) {
        $raw = $raw.Substring(1)
    }

    $plusIdx = $raw.IndexOf("+")
    if ($plusIdx -ge 0) {
        $raw = $raw.Substring(0, $plusIdx)
    }

    $corePart = $raw
    $dashIdx = $raw.IndexOf("-")
    if ($dashIdx -ge 0) {
        $corePart = $raw.Substring(0, $dashIdx)
    }

    $segments = $corePart.Split(".")
    if ($segments.Length -lt 2 -or $segments.Length -gt 4) {
        throw "Invalid version format '$raw'. Expected SemVer such as 1.0.0 or 1.0.0-beta.1."
    }

    $major = [int]$segments[0]
    $minor = [int]$segments[1]
    $patch = if ($segments.Length -ge 3) { [int]$segments[2] } else { 0 }
    $rev = if ($segments.Length -ge 4) { [int]$segments[3] } else { 0 }

    return [PSCustomObject]@{
        AppVersion     = $raw
        NumericVersion = "$major.$minor.$patch.$rev"
    }
}

function Find-InnoSetupCompiler([string]$explicitPath) {
    if (-not [string]::IsNullOrWhiteSpace($explicitPath)) {
        if (-not (Test-Path $explicitPath)) {
            throw "Specified Inno Setup compiler not found: $explicitPath"
        }
        return (Resolve-Path $explicitPath).Path
    }

    $cmd = Get-Command "ISCC.exe" -ErrorAction SilentlyContinue
    if ($cmd) {
        return $cmd.Source
    }

    $candidates = @(
        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
        "C:\Program Files\Inno Setup 6\ISCC.exe",
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe")
    )
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path $candidate)) {
            return $candidate
        }
    }

    throw "Inno Setup 6 compiler (ISCC.exe) not found. Install via 'winget install JRSoftware.InnoSetup' or 'choco install innosetup -y', or pass -InnoSetupPath."
}

$verInfo = Resolve-AppVersion -requestedVersion $Version -csprojPath $appProj
Write-Host "=== MiHomeWin Packaging ===" -ForegroundColor Cyan
Write-Host "AppVersion     : $($verInfo.AppVersion)"
Write-Host "NumericVersion : $($verInfo.NumericVersion)"
Write-Host "Configuration  : $Configuration"
Write-Host "PublishDir     : $PublishDir"
Write-Host "OutputDir      : $OutputDir"
if (-not [string]::IsNullOrWhiteSpace($GitHubRepository)) {
    Write-Host "GitHubRepo     : $GitHubRepository"
}

$msbuildArgs = @()
if ($SingleProcBuild) {
    $msbuildArgs += "-m:1"
}

if (-not $SkipTests) {
    Write-Host "`n[1/4] Running unit tests..." -ForegroundColor Cyan
    $testExtra = @()
    if ($SkipRestore) { $testExtra += "--no-restore" }

    & dotnet test $protocolTestsProj -c $Configuration @testExtra --verbosity normal
    if ($LASTEXITCODE -ne 0) { throw "MiHomeWin.Protocol.Tests failed with exit code $LASTEXITCODE" }

    & dotnet test $coreTestsProj -c $Configuration @testExtra --verbosity normal
    if ($LASTEXITCODE -ne 0) { throw "MiHomeWin.Core.Tests failed with exit code $LASTEXITCODE" }
}
else {
    Write-Host "`n[1/4] Skipping unit tests (-SkipTests)." -ForegroundColor Yellow
}

Write-Host "`n[2/4] Publishing self-contained win-x64 app..." -ForegroundColor Cyan
if (Test-Path $PublishDir) {
    Remove-Item -Path $PublishDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $PublishDir | Out-Null

$publishArgs = @(
    "publish", $appProj,
    "-c", $Configuration,
    "-p:PublishProfile=win-x64",
    "-p:Platform=x64",
    "-p:Version=$($verInfo.AppVersion)",
    "-p:AssemblyVersion=$($verInfo.NumericVersion)",
    "-p:FileVersion=$($verInfo.NumericVersion)",
    "-o", $PublishDir
)
if ($SkipRestore) {
    $publishArgs += "--no-restore"
}
if (-not [string]::IsNullOrWhiteSpace($GitHubRepository)) {
    $publishArgs += "-p:GitHubRepository=$GitHubRepository"
}
if ($msbuildArgs.Count -gt 0) {
    $publishArgs += $msbuildArgs
}

& dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

# Verify critical self-contained WinUI 3 artifacts exist
$requiredFiles = @(
    "MiHomeWin.App.exe",
    "MiHomeWin.App.dll",
    "MiHomeWin.Core.dll",
    "MiHomeWin.Protocol.dll",
    "MiHomeWin.App.pri",
    "Microsoft.UI.Xaml.Controls.pri",
    "coreclr.dll",
    "Microsoft.WindowsAppRuntime.dll",
    "Assets\AppIcon.ico"
)
foreach ($rel in $requiredFiles) {
    $full = Join-Path $PublishDir $rel
    if (-not (Test-Path $full)) {
        throw "Expected publish artifact missing: $full"
    }
}

# Remove any stray PDB symbols so user installer stays clean
Get-ChildItem -Path $PublishDir -Filter "*.pdb" -Recurse -ErrorAction SilentlyContinue | Remove-Item -Force

$publishedFileCount = (Get-ChildItem -Path $PublishDir -File -Recurse).Count
$publishedSizeMb = [Math]::Round(((Get-ChildItem -Path $PublishDir -File -Recurse | Measure-Object -Property Length -Sum).Sum / 1MB), 2)
Write-Host "Publish verified: $publishedFileCount files, $publishedSizeMb MB" -ForegroundColor Green

if ($SkipInstaller) {
    Write-Host "`n[3/4] Skipping Inno Setup build (-SkipInstaller)." -ForegroundColor Yellow
    return
}

Write-Host "`n[3/4] Compiling Inno Setup installer..." -ForegroundColor Cyan
$iscc = Find-InnoSetupCompiler -explicitPath $InnoSetupPath
Write-Host "Using ISCC     : $iscc"

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$resolvedPublish = (Resolve-Path $PublishDir).Path
$resolvedOutput = (Resolve-Path $OutputDir).Path

& $iscc `
    "/DMyAppVersion=$($verInfo.AppVersion)" `
    "/DMyNumericVersion=$($verInfo.NumericVersion)" `
    "/DPublishDir=$resolvedPublish" `
    "/DOutputDir=$resolvedOutput" `
    $issPath
if ($LASTEXITCODE -ne 0) { throw "Inno Setup compiler failed with exit code $LASTEXITCODE" }

$installerName = "MiHomeWin-Setup-$($verInfo.AppVersion)-win-x64.exe"
$installerPath = Join-Path $resolvedOutput $installerName
if (-not (Test-Path $installerPath)) {
    throw "Expected installer was not produced: $installerPath"
}

Write-Host "`n[4/4] Generating SHA256 checksum..." -ForegroundColor Cyan
$hash = (Get-FileHash -Path $installerPath -Algorithm SHA256).Hash.ToLowerInvariant()
$shaPath = "$installerPath.sha256"
[System.IO.File]::WriteAllText($shaPath, "$hash  $installerName`n", [System.Text.UTF8Encoding]::new($false))

$installerSizeMb = [Math]::Round(((Get-Item $installerPath).Length / 1MB), 2)
Write-Host "`nPackaging complete!" -ForegroundColor Green
Write-Host "Installer : $installerPath ($installerSizeMb MB)"
Write-Host "SHA256    : $hash"
Write-Host "Checksum  : $shaPath"
