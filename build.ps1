<#
.SYNOPSIS
    Builds the Double-Click to Equip mod and assembles the workshop-ready folder.

.DESCRIPTION
    Compiles src\*.cs against the game's own Managed assemblies (no NuGet, no network),
    then copies manifest.xml, the DLL, preview.png and the multi-language Workshop text

.PARAMETER GameDir
    Probably Stolen install folder. Auto-detected from the Steam library when omitted.

.PARAMETER Deploy
    Also copy the built folder into <GameDir>\Mods so the local game loads it.

.PARAMETER Author
    Overrides the <Author> element of the shipped manifest.
#>
[CmdletBinding()]
param(
    [string]$GameDir,
    [switch]$Deploy,
    [string]$Author,
    [string]$DistRoot
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $DistRoot) { $DistRoot = Join-Path $root 'dist' }

function Find-GameDir {
    $candidates = @()
    $candidates += (Join-Path (Split-Path $root -Parent) '')
    $vdf = @(
        'C:\Program Files (x86)\Steam\steamapps\libraryfolders.vdf',
        'D:\Steam\steamapps\libraryfolders.vdf',
        'E:\Steam\steamapps\libraryfolders.vdf'
    )
    $libraries = @()
    foreach ($file in $vdf) {
        if (Test-Path $file) {
            foreach ($m in [regex]::Matches((Get-Content $file -Raw), '"path"\s+"([^"]+)"')) {
                $libraries += $m.Groups[1].Value.Replace('\\', '\')
            }
        }
    }
    $libraries += @('C:\Program Files (x86)\Steam', 'D:\Steam', 'E:\Steam', 'E:\SteamLibrary')
    foreach ($lib in $libraries) {
        $candidate = Join-Path $lib 'steamapps\common\Probably Stolen'
        if (Test-Path (Join-Path $candidate 'Probably Stolen.exe')) { return $candidate }
    }
    return $null
}

if (-not $GameDir) { $GameDir = Find-GameDir }
if (-not $GameDir -or -not (Test-Path (Join-Path $GameDir 'Probably Stolen.exe'))) {
    throw 'Probably Stolen not found. Pass -GameDir "E:\SteamLibrary\steamapps\common\Probably Stolen".'
}

$managed = Join-Path $GameDir 'Probably Stolen_Data\Managed'
$outDir = Join-Path $DistRoot 'DoubleClickEquip'
$buildDir = Join-Path $root 'build'
New-Item -ItemType Directory -Force -Path $buildDir, $outDir | Out-Null

$sources = @(Get-ChildItem (Join-Path $root 'src') -Filter *.cs | Select-Object -ExpandProperty FullName)
if ($sources.Count -eq 0) { throw 'No sources found under src\.' }
$dllPath = Join-Path $buildDir 'DoubleClickEquip.dll'

# The game (Unity 2021, .NET Standard 2.1 profile) loads mods that reference netstandard 2.1.
# Prefer that reference pack so the built DLL matches every working Workshop mod;
# fall back to the game's own facades when only the .NET Framework is installed.
$netstandardRef = Get-ChildItem 'C:\Program Files\dotnet\packs\NETStandard.Library.Ref' -Directory -ErrorAction SilentlyContinue |
    Sort-Object Name -Descending |
    ForEach-Object { Join-Path $_.FullName 'ref\netstandard2.1' } |
    Where-Object { Test-Path (Join-Path $_ 'netstandard.dll') } |
    Select-Object -First 1

if ($netstandardRef) {
    $references = @('mscorlib.dll', 'netstandard.dll', 'System.dll', 'System.Core.dll') |
        ForEach-Object { Join-Path $netstandardRef $_ }
} else {
    $references = @('mscorlib.dll', 'netstandard.dll', 'System.dll', 'System.Core.dll') |
        ForEach-Object { Join-Path $managed $_ }
}
$references += @('Assembly-CSharp.dll', '0Harmony.dll', 'UnityEngine.CoreModule.dll') |
    ForEach-Object { Join-Path $managed $_ }

foreach ($reference in $references) {
    if (-not (Test-Path $reference)) { throw "Missing reference assembly: $reference" }
}
Write-Host "Reference profile: $(if ($netstandardRef) { 'netstandard2.1 (NETStandard.Library.Ref)' } else { 'game Managed facades' })"

$cscArgs = @('-nologo', '-nostdlib', '-optimize+', '-target:library', "-out:$dllPath") +
    ($references | ForEach-Object { "-r:$_" }) + $sources

# Prefer the modern Roslyn compiler shipped with any installed .NET SDK.
$roslyn = $null
$sdkRoot = 'C:\Program Files\dotnet\sdk'
if (Test-Path $sdkRoot) {
    $roslyn = Get-ChildItem $sdkRoot -Directory |
        Sort-Object { [version]($_.Name -replace '[^0-9\.].*$', '') } -Descending |
        ForEach-Object { Join-Path $_.FullName 'Roslyn\bincore\csc.dll' } |
        Where-Object { Test-Path $_ } |
        Select-Object -First 1
}

if ($roslyn) {
    $env:DOTNET_CLI_HOME = Join-Path $root '.dotnet-home'
    $env:DOTNET_NOLOGO = '1'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    & dotnet $roslyn @cscArgs
} else {
    $legacy = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path $legacy)) { throw 'No C# compiler found (need the .NET SDK or .NET Framework 4.x).' }
    & $legacy ($cscArgs | Where-Object { $_ -ne '-nostdlib' })
}

if ($LASTEXITCODE -ne 0 -or -not (Test-Path $dllPath)) { throw 'Compilation failed.' }

# Rebuild the shipped folder from scratch so removed language files really disappear.
if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

Copy-Item $dllPath (Join-Path $outDir 'DoubleClickEquip.dll') -Force
Copy-Item (Join-Path $root 'manifest.xml') (Join-Path $outDir 'manifest.xml') -Force

$preview = Join-Path $root 'Content\preview.png'
if (Test-Path $preview) { Copy-Item $preview (Join-Path $outDir 'preview.png') -Force }
$readme = Join-Path $root 'Content\README.txt'
if (Test-Path $readme) { Copy-Item $readme (Join-Path $outDir 'README.txt') -Force }

# Multi-language Workshop description: Chinese first, see tools\compose-workshop-description.ps1.
$composer = Join-Path $root 'tools\compose-workshop-description.ps1'
if (Test-Path $composer) {
    & $composer -Root $root
    $description = Join-Path $root 'Content\WorkshopDescription.txt'
    if (Test-Path $description) { Copy-Item $description (Join-Path $outDir 'WorkshopDescription.txt') -Force }
}

if ($Author) {
    $manifestPath = Join-Path $outDir 'manifest.xml'
    $text = Get-Content $manifestPath -Raw -Encoding UTF8
    $text = [regex]::Replace($text, '<Author>[^<]*</Author>', "<Author>$Author</Author>")
    [System.IO.File]::WriteAllText($manifestPath, $text, (New-Object System.Text.UTF8Encoding($false)))
}

if ($Deploy) {
    $mods = Join-Path $GameDir 'Mods'
    New-Item -ItemType Directory -Force -Path $mods | Out-Null
    $target = Join-Path $mods 'DoubleClickEquip'
    if (Test-Path $target) { Remove-Item $target -Recurse -Force }
    Copy-Item $outDir $target -Recurse -Force
    Write-Host "Deployed to $target"
}

$size = (Get-Item (Join-Path $outDir 'DoubleClickEquip.dll')).Length
$manifestText = Get-Content (Join-Path $outDir 'manifest.xml') -Raw -Encoding UTF8
$version = if ($manifestText -match '<ModVersion>([^<]+)</ModVersion>') { $Matches[1] } else { 'dev' }

$zip = Join-Path $DistRoot ("DoubleClickEquip_v{0}.zip" -f $version)
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $outDir '*') -DestinationPath $zip -Force

Write-Host "Built $dllPath ($size bytes, v$version)"

Write-Host "Workshop folder: $outDir"
Write-Host "Package: $zip"
