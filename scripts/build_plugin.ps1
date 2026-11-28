param(
    [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Tactical Breach Wizards',
    [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot),
    [switch]$SkipDeploy
)

$ErrorActionPreference = 'Stop'

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$managed = Join-Path $GameDir 'Tactical Breach Wizards_Data\Managed'
$bepCore = Join-Path $GameDir 'BepInEx\core'

$buildDir = Join-Path $RepoRoot 'build'
New-Item -ItemType Directory -Force -Path $buildDir | Out-Null
$outDll = Join-Path $buildDir 'TBWSimplifiedChinese.dll'
$srcFiles = Get-ChildItem (Join-Path $RepoRoot 'src') -Filter '*.cs' | Select-Object -ExpandProperty FullName

$refs = @(
    (Join-Path $bepCore 'BepInEx.dll'),
    (Join-Path $bepCore '0Harmony.dll'),
    (Join-Path $managed 'Assembly-CSharp.dll'),
    (Join-Path $managed 'UnityEngine.dll'),
    (Join-Path $managed 'UnityEngine.CoreModule.dll'),
    (Join-Path $managed 'UnityEngine.UI.dll'),
    (Join-Path $managed 'UnityEngine.UIModule.dll'),
    (Join-Path $managed 'UnityEngine.TextRenderingModule.dll'),
    (Join-Path $managed 'UnityEngine.TextCoreModule.dll'),
    (Join-Path $managed 'UnityEngine.AudioModule.dll'),
    (Join-Path $managed 'UnityEngine.InputLegacyModule.dll'),
    (Join-Path $managed 'Unity.TextMeshPro.dll'),
    (Join-Path $managed 'Ink-Libraries.dll'),
    (Join-Path $managed 'Newtonsoft.Json.dll'),
    (Join-Path $managed 'netstandard.dll')
)

$argList = @(
    '/nologo',
    '/target:library',
    '/optimize+',
    "/out:$outDll"
)
foreach ($r in $refs) {
    if (-not (Test-Path $r)) { throw "Missing reference DLL: $r" }
    $argList += "/reference:$r"
}
$argList += $srcFiles

Write-Output "Compiling TBWSimplifiedChinese.dll with csc.exe..."
& $csc @argList
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
}

if (-not $SkipDeploy) {
    $pluginTarget = Join-Path $GameDir 'BepInEx\plugins\TBWSimplifiedChinese'
    New-Item -ItemType Directory -Force -Path $pluginTarget | Out-Null
    Copy-Item -Path $outDll -Destination (Join-Path $pluginTarget 'TBWSimplifiedChinese.dll') -Force

    $transSrc = Join-Path $RepoRoot 'translations'
    $transDst = Join-Path $pluginTarget 'translations'
    if (Test-Path $transSrc) {
        if (Test-Path $transDst) { Remove-Item -Path $transDst -Recurse -Force }
        Copy-Item -Path $transSrc -Destination $transDst -Recurse -Force
    }

    $fontsSrc = Join-Path $RepoRoot 'fonts'
    $fontsDst = Join-Path $pluginTarget 'fonts'
    if (Test-Path $fontsSrc) {
        if (Test-Path $fontsDst) { Remove-Item -Path $fontsDst -Recurse -Force }
        Copy-Item -Path $fontsSrc -Destination $fontsDst -Recurse -Force
    }

    Write-Output "Deployed plugin and translations to: $pluginTarget"
    Get-ChildItem $pluginTarget | Select-Object Name, Length, PSIsContainer | Format-Table -AutoSize
} else {
    Write-Output "Built plugin at: $outDll"
}
