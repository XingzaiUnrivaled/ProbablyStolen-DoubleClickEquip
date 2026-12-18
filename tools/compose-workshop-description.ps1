# Assembles Content\WorkshopDescription.txt from the per-language sections in
# Content\Workshop. Chinese comes first, English second, then the rest.
param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'
$source = Join-Path $Root 'Content\Workshop'
$output = Join-Path $Root 'Content\WorkshopDescription.txt'

# Order matters: the Workshop page opens with Simplified Chinese.
$languages = @(
    @{ File = 'zh-CN.txt'; Label = '简体中文' },
    @{ File = 'en.txt'; Label = 'English' }
)

$builder = New-Object System.Text.StringBuilder
$index = ($languages | ForEach-Object { $_.Label }) -join ' · '
[void]$builder.AppendLine('[b]语言 / Languages:[/b] ' + $index)
[void]$builder.AppendLine('')

$first = $true
foreach ($language in $languages) {
    $path = Join-Path $source $language.File
    if (-not (Test-Path $path)) { Write-Warning "missing $($language.File), skipped"; continue }
    if (-not $first) {
        [void]$builder.AppendLine('[hr][/hr]')
        [void]$builder.AppendLine('')
    }
    $text = (Get-Content $path -Raw -Encoding UTF8).Trim()
    [void]$builder.AppendLine("[h1]$($language.Label)[/h1]")
    [void]$builder.AppendLine('')
    [void]$builder.AppendLine($text)
    [void]$builder.AppendLine('')
    $first = $false
}

$directory = Split-Path -Parent $output
if (-not (Test-Path $directory)) { New-Item -ItemType Directory -Force -Path $directory | Out-Null }
[System.IO.File]::WriteAllText($output, $builder.ToString(), (New-Object System.Text.UTF8Encoding($false)))

$text = $builder.ToString()
if ($text.Length -gt 8000) {
    Write-Warning "Workshop description is $($text.Length) characters; Steam rejects anything over 8000. Shorten Content\Workshop\*.txt."
}
$count = ([regex]::Matches($text, '\[h1\]')).Count
Write-Host "Workshop description: $output ($($languages.Count) languages, $count headings, $($text.Length) chars)"
