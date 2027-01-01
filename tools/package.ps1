<#
.SYNOPSIS
    Builds WinScrub staging layout for installer and portable ZIP artifacts.
.DESCRIPTION
    This script publishes both net10 and net48 builds for the specified
    architecture, creates the staging directory structure expected by the
    Inno Setup installer and the release workflow, and produces portable ZIPs.
.PARAMETER Architecture
    Target architecture: x64, x86, arm64
.PARAMETER Version
    Product version (default: from Directory.Build.props / CoreInfo.Version)
.PARAMETER Configuration
    Build configuration: Release (default), Debug
.PARAMETER StagingDir
    Root staging directory (default: ./staging)
.PARAMETER DotNetFxUrl
    URL to download .NET Framework 4.8 offline installer
.PARAMETER SkipDotNetFxDownload
    Skip downloading .NET Framework 4.8 offline installer
.EXAMPLE
    .\tools\package.ps1 -Architecture x64 -Version 0.1.0
.EXAMPLE
    .\tools\package.ps1 -Architecture arm64 -Version 0.1.0 -Configuration Release
#>

param(
    [Parameter(Mandatory=$true)]
    [ValidateSet('x64','x86','arm64')]
    [string]$Architecture,

    [string]$Version = '',

    [ValidateSet('Release','Debug')]
    [string]$Configuration = 'Release',

    [string]$StagingDir = 'staging',

    [string]$DotNetFxUrl = 'https://go.microsoft.com/fwlink/?linkid=2088631',

    [switch]$SkipDotNetFxDownload
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Get-Location
$srcDir = Join-Path $repoRoot 'src'
$assetsDir = Join-Path $repoRoot 'assets'
$stagingRoot = Join-Path $repoRoot $StagingDir
$payloadNet10 = Join-Path $stagingRoot 'payload-net10'
$payloadNet48 = Join-Path $stagingRoot 'payload-net48'
$portableDir = Join-Path $stagingRoot 'portable'
$dotnetFxDir = Join-Path $stagingRoot 'dotnetfx'

# Determine version
if (-not $Version) {
    $props = Get-Content (Join-Path $repoRoot 'Directory.Build.props') -Raw
    if ($props -match '<Version>([^<]+)</Version>') {
        $Version = $matches[1]
    } else {
        $coreInfo = Get-Content (Join-Path $srcDir 'WinScrub.Core\CoreInfo.cs') -Raw
        if ($coreInfo -match 'Version\s*=\s*"([^"]+)"') {
            $Version = $matches[1]
        } else {
            throw 'Could not determine version'
        }
    }
}
Write-Host "Version: $Version"
Write-Host "Architecture: $Architecture"
Write-Host "Configuration: $Configuration"

# Clean staging
if (Test-Path $stagingRoot) {
    Remove-Item $stagingRoot -Recurse -Force
}
New-Item $payloadNet10 -ItemType Directory -Force | Out-Null
New-Item $payloadNet48 -ItemType Directory -Force | Out-Null
New-Item $portableDir -ItemType Directory -Force | Out-Null
New-Item $dotnetFxDir -ItemType Directory -Force | Out-Null

# Runtime identifiers
$ridMap = @{
    x64   = 'win-x64'
    x86   = 'win-x86'
    arm64 = 'win-arm64'
}
$rid = $ridMap[$Architecture]

# Framework for net48
$net48Fx = 'net48'
$net10FxCli = 'net10.0'
$net10FxGui = 'net10.0-windows'

# Helper: publish a project
function Publish-Project {
    param(
        [string]$ProjectPath,
        [string]$Framework,
        [string]$Runtime,
        [string]$OutputDir
    )
    $args = @(
        'publish', $ProjectPath,
        '-c', $Configuration,
        '-f', $Framework,
        '-r', $Runtime,
        '--self-contained', ($Framework -like 'net10*'),
        '-o', $OutputDir,
        '-p:PublishSingleFile=false',
        '-p:PublishTrimmed=false',
        '-p:DebugType=none',
        '-p:DebugSymbols=false'
    )
    Write-Host "Publishing $ProjectPath ($Framework, $Runtime)..."
    & dotnet $args
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $ProjectPath ($Framework)" }
}

# 1. Publish WinScrub.Core (netstandard2.0 - just build)
Write-Host "Building WinScrub.Core..."
& dotnet build (Join-Path $srcDir 'WinScrub.Core\WinScrub.Core.csproj') -c $Configuration
if ($LASTEXITCODE -ne 0) { throw 'Core build failed' }

# 2. Publish WinScrub.Cli for net48 and net10 (CLI uses net10.0, not net10.0-windows)
Publish-Project (Join-Path $srcDir 'WinScrub.Cli\WinScrub.Cli.csproj') $net48Fx $rid $payloadNet48
Publish-Project (Join-Path $srcDir 'WinScrub.Cli\WinScrub.Cli.csproj') $net10FxCli $rid $payloadNet10

# 3. Publish WinScrub.Gui for net48 and net10 (GUI uses net10.0-windows)
Publish-Project (Join-Path $srcDir 'WinScrub.Gui\WinScrub.Gui.csproj') $net48Fx $rid $payloadNet48
Publish-Project (Join-Path $srcDir 'WinScrub.Gui\WinScrub.Gui.csproj') $net10FxGui $rid $payloadNet10

# 4. Copy assets (icon) to both payloads
Copy-Item (Join-Path $assetsDir 'app.ico') (Join-Path $payloadNet10 'app.ico') -Force
Copy-Item (Join-Path $assetsDir 'app.ico') (Join-Path $payloadNet48 'app.ico') -Force

# 5. Copy LICENSE
Copy-Item (Join-Path $repoRoot 'LICENSE') (Join-Path $payloadNet10 'LICENSE') -Force
Copy-Item (Join-Path $repoRoot 'LICENSE') (Join-Path $payloadNet48 'LICENSE') -Force

# 6. Create portable ZIP layout (uses net10 self-contained)
Write-Host "Creating portable layout..."
Copy-Item $payloadNet10\* $portableDir -Recurse -Force

# 7. Download .NET Framework 4.8 offline installer
if (-not $SkipDotNetFxDownload) {
    $dotnetFxExe = Join-Path $dotnetFxDir 'NDP48-x86-x64-AllOS-ENU.exe'
    if (-not (Test-Path $dotnetFxExe)) {
        Write-Host "Downloading .NET Framework 4.8 offline installer..."
        try {
            Invoke-WebRequest -Uri $DotNetFxUrl -OutFile $dotnetFxExe -UseBasicParsing
            Write-Host "Downloaded to $dotnetFxExe"
        } catch {
            Write-Warning "Failed to download .NET Framework 4.8 installer: $_"
            Write-Warning "You can manually place NDP48-x86-x64-AllOS-ENU.exe in $dotnetFxDir"
        }
    } else {
        Write-Host ".NET Framework 4.8 installer already present."
    }
}

# 8. Create SHA256SUMS for staging artifacts
function Get-FileHashSafe {
    param([string]$Path)
    if (Test-Path $Path) {
        $hash = (Get-FileHash -Path $Path -Algorithm SHA256).Hash.ToLower()
        $name = Split-Path $Path -Leaf
        return "$hash  $name"
    }
    return $null
}

$sums = @()
$sums += Get-FileHashSafe (Join-Path $portableDir 'WinScrub.exe')
$sums += Get-FileHashSafe (Join-Path $portableDir 'cli.winscrub.exe')
$sums += Get-FileHashSafe (Join-Path $portableDir 'WinScrub.Core.dll')
$sums += Get-FileHashSafe (Join-Path $payloadNet10 'WinScrub.exe')
$sums += Get-FileHashSafe (Join-Path $payloadNet10 'cli.winscrub.exe')
$sums += Get-FileHashSafe (Join-Path $payloadNet10 'WinScrub.Core.dll')
$sums += Get-FileHashSafe (Join-Path $payloadNet48 'WinScrub.exe')
$sums += Get-FileHashSafe (Join-Path $payloadNet48 'cli.winscrub.exe')
$sums += Get-FileHashSafe (Join-Path $payloadNet48 'WinScrub.Core.dll')

$sums = $sums | Where-Object { $_ }
$sumsPath = Join-Path $stagingRoot 'SHA256SUMS.txt'
$sums -join "`n" | Set-Content -Encoding UTF8 $sumsPath
Write-Host "SHA256SUMS written to $sumsPath"

# 9. Summary
Write-Host ""
Write-Host "=== Staging layout complete ==="
Write-Host "Staging root: $stagingRoot"
Write-Host "payload-net10: $payloadNet10"
Write-Host "payload-net48: $payloadNet48"
Write-Host "portable: $portableDir"
Write-Host "dotnetfx: $dotnetFxDir"
Write-Host "SHA256SUMS: $sumsPath"
Write-Host ""
Write-Host "Next steps:"
Write-Host "  - Run Inno Setup compiler on installer/WinScrub.iss with -DArch=$Architecture"
Write-Host "  - Portable ZIP: compress $portableDir to WinScrub-$Version-$Architecture-portable.zip"
Write-Host "  - Installer output: WinScrub-$Version-$Architecture-setup.exe"