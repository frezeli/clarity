# Recomputes sha256 + size for every item in gallery\index.json whose "file" is a path inside gallery\.
# Run after adding or changing gallery files:  powershell -File tools\update-gallery.ps1
# Items hosted elsewhere (https URLs) must have their sha256 filled in by hand.
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..\gallery')
$indexPath = Join-Path $root 'index.json'
$index = Get-Content $indexPath -Raw | ConvertFrom-Json
$ids = @{}
foreach ($item in $index.items) {
    if ($ids.ContainsKey($item.id)) { throw "Duplicate id: $($item.id)" }
    $ids[$item.id] = $true
    if ($item.type -notin 'preset', 'crosshair', 'pack') { throw "$($item.id): type must be preset, crosshair or pack" }
    if ($item.file -match '^https://') { if (-not $item.sha256) { throw "$($item.id): external file needs a sha256" }; continue }
    if ($item.file -match '\.\.') { throw "$($item.id): file path may not contain '..'" }
    $path = Join-Path $root $item.file
    if (-not (Test-Path $path)) { throw "$($item.id): missing file $($item.file)" }
    $hash = (Get-FileHash $path -Algorithm SHA256).Hash.ToLowerInvariant()
    $size = (Get-Item $path).Length
    $item | Add-Member -NotePropertyName sha256 -NotePropertyValue $hash -Force
    $item | Add-Member -NotePropertyName size -NotePropertyValue $size -Force
}
$json = $index | ConvertTo-Json -Depth 6
[IO.File]::WriteAllText($indexPath, $json + "`n", (New-Object Text.UTF8Encoding($false)))
"Updated $($index.items.Count) items in $indexPath"
