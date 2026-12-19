param([switch]$PathOnly)

$ErrorActionPreference = 'Stop'
$source = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Assets\ControlLab\Scripts\AppVersion.cs') -Raw
if ($source -notmatch 'const\s+string\s+Current\s*=\s*"(\d+\.\d+\.\d+)"') {
    throw 'Cannot read the Unity version.'
}
$version = $Matches[1]
# A regular build and a side-by-side preview can coexist. Never silently open
# an earlier lesson when the executable from the previous session is in use.
$players = foreach ($folder in @('Windows', "Windows-$version")) {
    $directory = Join-Path $PSScriptRoot "Builds\$folder"
    $marker = Join-Path $directory 'build-info.json'
    $player = Join-Path $directory 'ControlLab Unity.exe'
    if ((Test-Path -LiteralPath $marker -PathType Leaf) -and (Test-Path -LiteralPath $player -PathType Leaf)) {
        $build = Get-Content -LiteralPath $marker -Raw | ConvertFrom-Json
        if ($build.productId -eq 'controllab-unity' -and $build.version -eq $version) {
            Get-Item -LiteralPath $marker
        }
    }
}
$latest = $players | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
if (-not $latest) { throw "ControlLab $version has not been built. Run Build-Windows.cmd first." }
$executable = Join-Path $latest.DirectoryName 'ControlLab Unity.exe'
if ($PathOnly) { $executable; return }
Start-Process -FilePath $executable -WorkingDirectory $latest.DirectoryName -WindowStyle Normal
