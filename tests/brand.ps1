param([switch]$ArtOnly, [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'dist\previews'), [switch]$ControlsOnly, [switch]$TravelOnly)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath (Join-Path $framework 'csc.exe'))) {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
}
$compiler = Join-Path $framework 'csc.exe'
$executable = Join-Path ([IO.Path]::GetTempPath()) "nondara-Preview-$([Guid]::NewGuid().ToString('N')).exe"
try {
    $references = @('System.Drawing.dll', 'System.Windows.Forms.dll', 'Accessibility.dll', 'System.Web.Extensions.dll',
        'System.IO.Compression.dll', 'System.Xml.Linq.dll') |
        ForEach-Object { "/r:$(Join-Path $framework $_)" }
    $petResource = & (Join-Path $root 'assets\CompilePet.ps1') -Root $root -Compiler $compiler
    $sources = Get-ChildItem -LiteralPath $root -Filter '*.cs' -File | ForEach-Object { $_.FullName }
    $main = if ($ControlsOnly) { "nondara.ControlPreview" } elseif ($ArtOnly) { "nondara.ArtPreview" } else { "nondara.BrandPreview" }
    & $compiler /nologo /target:exe /codepage:65001 /langversion:5 /optimize+ "/main:$main" @references "/out:$executable" "/win32manifest:$(Join-Path $root 'app.manifest')" "/win32icon:$(Join-Path $root 'assets\nondara.ico')" $petResource @sources (Join-Path $PSScriptRoot 'ControlPreview.cs') (Join-Path $PSScriptRoot 'BrandPreview.cs') (Join-Path $PSScriptRoot 'ArtPreview.cs') (Join-Path $PSScriptRoot 'DesktopLayerSmoke.cs')
    if ($LASTEXITCODE -ne 0) { throw "Preview compilation failed with code $LASTEXITCODE." }
    $mode = if ($TravelOnly) { 'travel' } else { 'standard' }
    & $executable ([IO.Path]::GetFullPath($OutputDirectory)) $mode
    if ($LASTEXITCODE -ne 0) { throw "Rendering failed with code $LASTEXITCODE." }
} finally {
    if (Test-Path -LiteralPath $executable) { Remove-Item -LiteralPath $executable }
}
