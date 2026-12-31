# Compile complete animation cels for the desktop renderer. The raw illustration
# sheets stay in the source tree; the exe contains one small texture pack.
param([Parameter(Mandatory=$true)][string]$Root, [Parameter(Mandatory=$true)][string]$Compiler)
$ErrorActionPreference = 'Stop'
$out = Join-Path $Root 'dist\generated'
$null = New-Item -Path $out -ItemType Directory -Force
$pack = Join-Path $out 'kitten.pack'
$assets = Join-Path $Root 'assets\companion'
$companion = Join-Path $Root 'src\Companion'
$sources = @((Join-Path $PSScriptRoot 'PetAtlas.cs'), (Join-Path $PSScriptRoot 'PetMotion.cs'),
             (Join-Path $companion 'KittenFilm.cs'), (Join-Path $companion 'KittenFilm.Activities.cs'))
$inputs = @($PSCommandPath) + $sources + @(Get-ChildItem -LiteralPath $assets -Filter 'kitten-*.png' | ForEach-Object { $_.FullName })
if (-not (Test-Path -LiteralPath $pack) -or
    ($inputs | Where-Object { (Get-Item -LiteralPath $_).LastWriteTimeUtc -ge (Get-Item -LiteralPath $pack).LastWriteTimeUtc })) {
    $work = "$pack.$([guid]::NewGuid().ToString('N')).tmp"
    $tool = "$work.exe"
    try {
        & $Compiler /nologo /target:exe /codepage:65001 /langversion:5 /optimize+ /r:System.Core.dll /r:System.Drawing.dll "/out:$tool" @sources | Out-Host
        if ($LASTEXITCODE -ne 0) { throw 'Pet atlas compiler build failed.' }
        & $tool $assets $work | Out-Host
        if ($LASTEXITCODE -ne 0) { throw 'Could not prepare the calico textures.' }
        Move-Item -LiteralPath $work -Destination $pack -Force
    } finally {
        if (Test-Path -LiteralPath $tool) { Remove-Item -LiteralPath $tool }
        if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work }
    }
}
"/resource:$pack,nondara.Kitten.pack"
