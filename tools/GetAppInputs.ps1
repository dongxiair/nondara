# Shared csc inputs for the application, UI tests and animated previews.
param([Parameter(Mandatory=$true)][string]$Compiler)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$src = Join-Path $root 'src'

"/win32manifest:$(Join-Path $src 'app.manifest')"
"/win32icon:$(Join-Path $root 'assets\brand\nondara.ico')"
"/resource:$(Join-Path $root 'LICENSE'),LICENSE"
& (Join-Path $PSScriptRoot 'CompilePet.ps1') -Root $root -Compiler $Compiler

# Retain the original file order for partial classes split across folders.
Get-ChildItem -LiteralPath $src -Filter '*.cs' -File -Recurse |
    Sort-Object Name, FullName | ForEach-Object { $_.FullName }
