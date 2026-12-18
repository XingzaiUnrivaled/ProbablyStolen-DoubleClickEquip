# Publishes dist\DoubleClickEquip to the Steam Workshop with steamcmd.
#
# Steam's uploader needs an interactive Steam login, so run this from a normal
# terminal where you can type the password and the Steam Guard code yourself.
[CmdletBinding()]
param(
    [string]$SteamCmd = '',
    [Parameter(Mandatory = $true)][string]$Username,
    [string]$PublishedFileId = '0',
    [ValidateSet('public', 'friends', 'private', 'unlisted')][string]$Visibility = 'public',
    [string]$Changenote = '',
    [string]$Title,
    [string]$DescriptionFile,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$content = Join-Path $root 'dist\DoubleClickEquip'
$preview = Join-Path $root 'Content\preview.png'
if (-not $DescriptionFile) { $DescriptionFile = Join-Path $root 'Content\WorkshopDescription.txt' }
$vdf = Join-Path $root 'dist\workshop_item.vdf'
$idFile = Join-Path $root 'dist\publishedfileid.txt'

function Find-SteamCmd {
    $candidates = @(
        $SteamCmd,
        (Join-Path $root 'tools\steamcmd\steamcmd.exe'),
        'C:\steamcmd\steamcmd.exe',
        'D:\steamcmd\steamcmd.exe',
        'E:\steamcmd\steamcmd.exe',
        (Join-Path $env:LOCALAPPDATA 'steamcmd\steamcmd.exe'),
        (Join-Path $env:ProgramFiles 'steamcmd\steamcmd.exe'),
        'D:\Steam\bin\steamcmd.exe',
        'C:\Program Files (x86)\Steam\bin\steamcmd.exe'
    ) | Where-Object { $_ }
    foreach ($candidate in $candidates) { if (Test-Path $candidate) { return (Resolve-Path $candidate).Path } }
    $onPath = Get-Command steamcmd -ErrorAction SilentlyContinue
    if ($onPath) { return $onPath.Source }
    return $null
}

if (-not (Test-Path (Join-Path $content 'manifest.xml'))) {
    throw "Workshop folder missing. Run build.ps1 first: $content"
}
if (-not (Test-Path $preview)) { throw "Preview image missing: $preview" }
if (-not (Test-Path $DescriptionFile)) { throw "Description missing: $DescriptionFile" }

if (-not $Title) {
    $manifest = Get-Content (Join-Path $content 'manifest.xml') -Raw -Encoding UTF8
    $Title = if ($manifest -match '<Name>([^<]+)</Name>') { $Matches[1].Trim() } else { 'Double-Click to Equip' }
}

$visibilityId = switch ($Visibility) {
    'public' { '0' }
    'friends' { '1' }
    'private' { '2' }
    'unlisted' { '3' }
}

function ConvertTo-VdfString([string]$value) {
    # Two KeyValues quirks, both verified against steamcmd:
    #  - \" is not an escape: the quote ends the value and the rest becomes a key name;
    #  - \n is stored literally, so the Workshop page would show "\n" instead of a break.
    # Real newlines are legal inside a quoted value, so keep them.
    return $value.Replace('\', '\\').Replace('"', "'") -replace "`r`n", "`n"
}

$description = (Get-Content $DescriptionFile -Raw -Encoding UTF8).Trim()
if ($description.Length -gt 8000) {
    Write-Warning "Description is $($description.Length) characters; Steam accepts at most 8000."
}

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add('"workshopitem"')
$lines.Add('{')
$lines.Add('    "appid"          "4348910"')
$lines.Add(('    "publishedfileid" "{0}"' -f $PublishedFileId))
$lines.Add(('    "contentfolder"   "{0}"' -f (ConvertTo-VdfString $content)))
$lines.Add(('    "previewfile"     "{0}"' -f (ConvertTo-VdfString $preview)))
$lines.Add(('    "visibility"      "{0}"' -f $visibilityId))
$lines.Add(('    "title"           "{0}"' -f (ConvertTo-VdfString $Title)))
$lines.Add(('    "description"     "{0}"' -f (ConvertTo-VdfString $description)))
$lines.Add(('    "changenote"      "{0}"' -f (ConvertTo-VdfString $Changenote)))
$lines.Add('}')

$directory = Split-Path -Parent $vdf
if (-not (Test-Path $directory)) { New-Item -ItemType Directory -Force -Path $directory | Out-Null }
[System.IO.File]::WriteAllLines($vdf, $lines, (New-Object System.Text.UTF8Encoding($false)))

Write-Host '--- pre-flight ---'
Write-Host ("title        : {0}" -f $Title)
Write-Host ("content      : {0} ({1} file(s))" -f $content, (Get-ChildItem $content -Recurse -File).Count)
Write-Host ("preview      : {0}" -f $preview)
Write-Host ("description  : {0} chars" -f $description.Length)
Write-Host ("visibility   : {0}" -f $Visibility)
Write-Host ("item id      : {0} (0 = create a new item)" -f $PublishedFileId)
Write-Host ("vdf          : {0}" -f $vdf)
$detected = Find-SteamCmd
Write-Host ("steamcmd     : {0}" -f $(if ($detected) { $detected } else { 'not found (see instructions below)' }))

if ($DryRun) {
    Write-Host '--- workshop_item.vdf (first lines) ---'
    Get-Content $vdf -Encoding UTF8 | Select-Object -First 7
    Write-Host 'Dry run: nothing uploaded.'
    return
}

$steamCmdPath = Find-SteamCmd
if (-not $steamCmdPath) {
    Write-Host ''
    Write-Host 'steamcmd.exe not found.'
    Write-Host '  1. Download https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip'
    Write-Host '  2. Extract it, for example to C:\steamcmd'
    Write-Host '  3. Rerun this script with -SteamCmd C:\steamcmd\steamcmd.exe'
    Write-Host ''
    Write-Host "The prepared VDF can also be used by hand: steamcmd +login <account> +workshop_build_item `"$vdf`" +quit"
    return
}

Write-Host ''
Write-Host 'Uploading. Type your Steam password and Steam Guard code when steamcmd asks.'

# Current steamcmd exposes "workshop_build_item"; older builds only knew
# "workshop_builder" (that name is gone from the modern console, so trying it
# first wastes a login round-trip on every machine).
function Invoke-WorkshopBuild([string]$command) {
    $script:uploadLog = @()
    & $steamCmdPath +login $Username "+$command" $vdf +quit 2>&1 | Tee-Object -Variable script:uploadLog | ForEach-Object { $_ }
}

$maxAttempts = 3
for ($attempt = 1; $attempt -le $maxAttempts; $attempt++) {
    Invoke-WorkshopBuild 'workshop_build_item'
    $logText = ($script:uploadLog | Out-String)
    if ($logText -match '(?i)command not found') {
        Write-Host ''
        Write-Host 'This steamcmd build does not know workshop_build_item; retrying with the legacy name workshop_builder.'
        Invoke-WorkshopBuild 'workshop_builder'
        $logText = ($script:uploadLog | Out-String)
    }

    $networkFailure = $logText -match '(?i)Timeout uploading|Failed to update workshop item|Failed to create new workshop item'
    if (-not $networkFailure -or $attempt -eq $maxAttempts) { break }
    Write-Host ''
    Write-Host "Upload attempt $attempt failed at the SteamPipe stage; retrying in 5 seconds ($attempt/$maxAttempts)."
    Start-Sleep -Seconds 5
}

$created = $null
foreach ($line in $script:uploadLog) {
    if ("$line" -match '(?i)published file id[^0-9]*(\d{5,})') { $created = $Matches[1] }
    elseif ("$line" -match '(?i)publishedfileid[^0-9]*(\d{5,})') { $created = $Matches[1] }
    elseif ("$line" -match '(?i)\bitem\s*id[^0-9]*(\d{5,})') { $created = $Matches[1] }
    elseif ("$line" -match '(?i)workshop item[^0-9]*(\d{5,})') { $created = $Matches[1] }
}

if ($created) {
    [System.IO.File]::WriteAllText($idFile, $created, (New-Object System.Text.UTF8Encoding($false)))
    Write-Host ''
    Write-Host "Workshop item id: $created"
    Write-Host "Page: https://steamcommunity.com/sharedfiles/filedetails/?id=$created"
    Write-Host 'For later updates reuse it:'
    Write-Host ("  powershell -ExecutionPolicy Bypass -File .\scripts\publish-workshop.ps1 -Username {0} -PublishedFileId {1} -Changenote `"1.1.2 ...`"" -f $Username, $created)
} else {
    Write-Warning "Upload finished but no item id was found in the output. Check the log above; if it created an item, its id is on the Workshop page of your profile."
}

if ($logText -match '(?i)command not found') {
    throw "This steamcmd build has no workshop upload command. Use the steamcmd from the Steamworks SDK ContentBuilder instead."
}
if ($LASTEXITCODE -ne 0) { throw "steamcmd exited with $LASTEXITCODE" }
