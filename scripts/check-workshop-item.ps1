# Prints the live state of a Workshop item through the public Steam Web API.
# Usage: powershell -ExecutionPolicy Bypass -File .\scripts\check-workshop-item.ps1 -ItemId 3849050859
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$ItemId,
    [string]$OutFile
)

$ErrorActionPreference = 'Stop'
if (-not $OutFile) { $OutFile = Join-Path (Split-Path -Parent $PSScriptRoot) 'build\item.json' }
$directory = Split-Path -Parent $OutFile
if (-not (Test-Path $directory)) { New-Item -ItemType Directory -Force -Path $directory | Out-Null }

$body = "itemcount=1&publishedfileids[0]=$ItemId"
& curl.exe -sS --ssl-no-revoke --max-time 40 -X POST -d $body -o $OutFile 'https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/' | Out-Null
if (-not (Test-Path $OutFile)) { throw 'Steam API did not answer.' }

$response = Get-Content $OutFile -Raw -Encoding UTF8 | ConvertFrom-Json
$item = $response.response.publishedfiledetails[0]
if (-not $item) { throw "Steam returned no details for item $ItemId." }

$visibility = switch ("$($item.visibility)") {
    '0' { 'public' }
    '1' { 'friends only' }
    '2' { 'private' }
    '3' { 'unlisted' }
    default { $item.visibility }
}

Write-Host "title        : $($item.title)"
Write-Host "item id      : $ItemId"
Write-Host "visibility   : $visibility"
Write-Host "banned       : $($item.banned)"
Write-Host "file size    : $($item.file_size) bytes"
Write-Host "preview      : $($item.preview_url)"
Write-Host "created      : $([datetimeoffset]::FromUnixTimeSeconds([int64]$item.time_created).ToLocalTime())"
Write-Host "updated      : $([datetimeoffset]::FromUnixTimeSeconds([int64]$item.time_updated).ToLocalTime())"
Write-Host "tags         : $(($item.tags | ForEach-Object { $_.tag }) -join ', ')"
Write-Host ''
Write-Host 'description (first 400 chars):'
Write-Host ($item.description.Substring(0, [Math]::Min(400, $item.description.Length)))
Write-Host ''
Write-Host "page: https://steamcommunity.com/sharedfiles/filedetails/?id=$ItemId"
