param(
    [string]$Executable = (Join-Path (Split-Path -Parent $PSScriptRoot) 'dist\nondara.exe'),
    [ValidateSet('normal','direct','daily')] [string]$Mode = 'daily',
    [string]$CaptureDirectory
)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$target=(Resolve-Path -LiteralPath $Executable).Path
$runner=Join-Path (Split-Path -Parent $target) "WidgetClick-$([Guid]::NewGuid().ToString('N')).exe"
try {
    & $compiler /nologo /target:exe /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Core.dll "/r:$target" /langversion:5 /codepage:65001 "/win32manifest:$(Join-Path $root 'src\app.manifest')" "/out:$runner" (Join-Path $PSScriptRoot 'desktop\WidgetClick.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Widget click test did not compile.' }
    if ($CaptureDirectory) { & $runner $Mode ([IO.Path]::GetFullPath($CaptureDirectory)) }
    else { & $runner $Mode }
    if ($LASTEXITCODE -ne 0) { throw "Widget click check failed in $Mode mode." }
} finally {
    if (Test-Path -LiteralPath $runner) { Remove-Item -LiteralPath $runner }
}
