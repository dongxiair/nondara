param(
    [string]$Executable = (Join-Path (Split-Path -Parent $PSScriptRoot) 'dist\nondara.exe'),
    [ValidateSet('saved','default','normal')]
    [string]$Mode = 'saved',
    [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'dist\display2'),
    [switch]$StartupOnly,
    [switch]$MenusOnly
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
$target = (Resolve-Path -LiteralPath $Executable).Path
$folder = [IO.Path]::GetFullPath((Join-Path $OutputDirectory $Mode))
$null = New-Item -ItemType Directory -Path $folder -Force
$runner = Join-Path ([IO.Path]::GetTempPath()) "nondara-Display2-$([Guid]::NewGuid().ToString('N')).exe"
try {
    & $compiler /nologo /target:exe /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Core.dll /langversion:5 /codepage:65001 "/win32manifest:$(Join-Path $root 'src\app.manifest')" "/win32icon:$(Join-Path $root 'assets\brand\nondara.ico')" "/out:$runner" (Join-Path $PSScriptRoot 'desktop\SecondDisplay.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Display test did not compile.' }
    if ($StartupOnly) { & $runner $target $folder $Mode --startup-only }
    elseif ($MenusOnly) { & $runner $target $folder $Mode --menus-only }
    else { & $runner $target $folder $Mode }
    if ($LASTEXITCODE -ne 0) { throw "Display 2 check failed in $Mode mode." }
} finally {
    if (Test-Path -LiteralPath $runner) { Remove-Item -LiteralPath $runner }
}
