param(
    [string]$Version = '',
    [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Tactical Breach Wizards',
    [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot),
    [switch]$SkipBuild,
    [switch]$SkipValidate
)

$ErrorActionPreference = 'Stop'

if ([string]::IsNullOrWhiteSpace($Version)) {
    $pluginCsPath = Join-Path $RepoRoot 'src\Plugin.cs'
    if (-not (Test-Path $pluginCsPath)) {
        throw "Missing Plugin.cs at: $pluginCsPath"
    }
    $pluginText = [System.IO.File]::ReadAllText($pluginCsPath)
    $match = [regex]::Match($pluginText, 'PluginVersion\s*=\s*"([^"]+)"')
    if (-not $match.Success) {
        throw "Could not parse PluginVersion from: $pluginCsPath"
    }
    $Version = $match.Groups[1].Value
}
$Version = $Version.Trim().TrimStart('v')

if (-not $SkipBuild) {
    & (Join-Path $PSScriptRoot 'build_plugin.ps1') -GameDir $GameDir -RepoRoot $RepoRoot -SkipDeploy
}

if (-not $SkipValidate) {
    $managedDir = Join-Path $GameDir 'Tactical Breach Wizards_Data\Managed'
    & (Join-Path $PSScriptRoot 'validate_ink.ps1') -ManagedDir $managedDir -RepoRoot $RepoRoot
}

$buildDir = Join-Path $RepoRoot 'build'
New-Item -ItemType Directory -Force -Path $buildDir | Out-Null

$dllPath = Join-Path $buildDir 'TBWSimplifiedChinese.dll'
if (-not (Test-Path $dllPath)) {
    throw "Missing compiled plugin DLL at: $dllPath"
}

$stageRoot = Join-Path $buildDir 'release_stage'
$pluginStage = Join-Path $stageRoot 'BepInEx\plugins\TBWSimplifiedChinese'
$zipName = "TBWSimplifiedChinese-v$Version.zip"
$zipPath = Join-Path $buildDir $zipName
$shaPath = "$zipPath.sha256"

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$entryCount = 0
try {
    if (Test-Path $stageRoot) {
        Remove-Item -Path $stageRoot -Recurse -Force
    }
    New-Item -ItemType Directory -Force -Path $pluginStage | Out-Null

    # Compiled plugin DLL
    Copy-Item -Path $dllPath -Destination (Join-Path $pluginStage 'TBWSimplifiedChinese.dll') -Force

    # Runtime translations (strings, regex patterns, Ink scripts)
    $transStage = Join-Path $pluginStage 'translations'
    $inkStage = Join-Path $transStage 'ink'
    New-Item -ItemType Directory -Force -Path $inkStage | Out-Null
    Copy-Item -Path (Join-Path $RepoRoot 'translations\strings.json') -Destination (Join-Path $transStage 'strings.json') -Force
    Copy-Item -Path (Join-Path $RepoRoot 'translations\patterns.json') -Destination (Join-Path $transStage 'patterns.json') -Force
    Get-ChildItem -Path (Join-Path $RepoRoot 'translations\ink') -Filter '*.json' -File | ForEach-Object {
        Copy-Item -Path $_.FullName -Destination (Join-Path $inkStage $_.Name) -Force
    }

    # Bundled SIL OFL 1.1 fonts and attribution/license file
    $fontsStage = Join-Path $pluginStage 'fonts'
    New-Item -ItemType Directory -Force -Path $fontsStage | Out-Null
    Copy-Item -Path (Join-Path $RepoRoot 'fonts\LICENSE.txt') -Destination (Join-Path $fontsStage 'LICENSE.txt') -Force
    Get-ChildItem -Path (Join-Path $RepoRoot 'fonts') -File | Where-Object { $_.Extension -in '.otf', '.ttf' } | ForEach-Object {
        Copy-Item -Path $_.FullName -Destination (Join-Path $fontsStage $_.Name) -Force
    }

    # Root license, license texts, and documentation
    Copy-Item -Path (Join-Path $RepoRoot 'LICENSE') -Destination (Join-Path $pluginStage 'LICENSE') -Force
    Copy-Item -Path (Join-Path $RepoRoot 'README.md') -Destination (Join-Path $pluginStage 'README.md') -Force
    Copy-Item -Path (Join-Path $RepoRoot 'README.zh-CN.md') -Destination (Join-Path $pluginStage 'README.zh-CN.md') -Force

    $licensesStage = Join-Path $pluginStage 'LICENSES'
    New-Item -ItemType Directory -Force -Path $licensesStage | Out-Null
    Copy-Item -Path (Join-Path $RepoRoot 'LICENSES\MIT.txt') -Destination (Join-Path $licensesStage 'MIT.txt') -Force
    Copy-Item -Path (Join-Path $RepoRoot 'LICENSES\CC-BY-NC-SA-4.0.txt') -Destination (Join-Path $licensesStage 'CC-BY-NC-SA-4.0.txt') -Force

    if (Test-Path $zipPath) {
        Remove-Item -Path $zipPath -Force
    }

    $stageRootFull = [System.IO.Path]::GetFullPath($stageRoot).TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
    $zip = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        $stagedFiles = Get-ChildItem -Path $stageRoot -Recurse -File | Sort-Object FullName
        foreach ($file in $stagedFiles) {
            $full = [System.IO.Path]::GetFullPath($file.FullName)
            $relPath = $full.Substring($stageRootFull.Length).Replace('\', '/')
            [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $zip,
                $full,
                $relPath,
                [System.IO.Compression.CompressionLevel]::Optimal
            ) | Out-Null
            $entryCount++
        }
    }
    finally {
        if ($null -ne $zip) {
            $zip.Dispose()
        }
    }
}
finally {
    if (Test-Path $stageRoot) {
        Remove-Item -Path $stageRoot -Recurse -Force
    }
}

$hash = (Get-FileHash -Path $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
$shaContent = "$hash  $zipName`n"
[System.IO.File]::WriteAllText($shaPath, $shaContent, [System.Text.UTF8Encoding]::new($false))

$sizeMb = [Math]::Round(((Get-Item $zipPath).Length / 1MB), 2)
Write-Output "Packaged release archive: $zipPath"
Write-Output ("Size: {0:N2} MB | Entries: {1}" -f $sizeMb, $entryCount)
Write-Output "SHA-256: $hash ($shaPath)"
