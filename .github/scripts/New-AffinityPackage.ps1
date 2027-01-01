param(
    [Parameter(Mandatory)]
    [string] $ArchivePath
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$build = Join-Path $repo 'Affinity\bin\Release\net48'
$ArchivePath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ArchivePath)

# ZIP entry names are relative to the SimHub install directory.
$files = [ordered]@{}
foreach ($path in @(
    'Affinity.dll'
    'System.Data.SQLite.dll'
    'x64/SQLite.Interop.dll'
    'x86/SQLite.Interop.dll'
    'PluginsData/Affinity/rrre_track_id_map.json'
    'PluginsData/Affinity/sqlite-native/x64/SQLite.Interop.dll'
    'PluginsData/Affinity/sqlite-native/x86/SQLite.Interop.dll'
)) {
    $files[$path] = Join-Path $build $path
}

foreach ($name in 'Affinity Distance', 'Affinity Distance Slim') {
    $template = "DashTemplates/$name/$name.djson"
    foreach ($suffix in '', '.metadata', '.ressources', '.png', '.00.png') {
        $path = $template + $suffix
        $files[$path] = Join-Path $repo $path
    }

    $dashboard = Get-Content -LiteralPath $files[$template] -Raw | ConvertFrom-Json -AsHashtable
    $metadata = Get-Content -LiteralPath $files["$template.metadata"] -Raw | ConvertFrom-Json -AsHashtable
    if (!$dashboard.IsOverlay -or !$metadata.IsOverlay -or $metadata.Title -ne $name) {
        throw "Invalid SimHub overlay or metadata for $name"
    }
}

foreach ($source in $files.Values) {
    if (!(Test-Path -LiteralPath $source -PathType Leaf) -or (Get-Item -LiteralPath $source).Length -eq 0) {
        throw "Missing or empty package file: $source"
    }
}

$zip = [System.IO.Compression.ZipFile]::Open($ArchivePath, 'Create')
try {
    foreach ($path in $files.Keys) {
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $files[$path], $path) | Out-Null
    }
} finally {
    $zip.Dispose()
}

$zip = [System.IO.Compression.ZipFile]::OpenRead($ArchivePath)
try {
    foreach ($path in $files.Keys) {
        if ($zip.GetEntry($path).Length -ne (Get-Item -LiteralPath $files[$path]).Length) {
            throw "Missing or incomplete ZIP entry: $path"
        }
    }
} finally {
    $zip.Dispose()
}

$hash = (Get-FileHash -LiteralPath $ArchivePath -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  $(Split-Path -Leaf $ArchivePath)" | Set-Content -LiteralPath "$ArchivePath.sha256" -Encoding ascii
Write-Host "Verified $($files.Count) files in $ArchivePath"
