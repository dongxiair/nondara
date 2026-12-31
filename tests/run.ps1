param([switch]$Ui, [string]$GanttOutput)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
$executable = Join-Path ([System.IO.Path]::GetTempPath()) "nondara-CoreTests-$([Guid]::NewGuid().ToString('N')).exe"
try {
    $core = Get-ChildItem -LiteralPath (Join-Path $root 'src\Core') -File -Filter '*.cs' -Recurse |
        Sort-Object Name, FullName | ForEach-Object { $_.FullName }
    & $compiler /nologo /target:exe /codepage:65001 /langversion:5 /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.Xml.Linq.dll "/out:$executable" @core (Join-Path $PSScriptRoot 'core\CoreTests.cs')
    if ($LASTEXITCODE -ne 0) { throw "Test compilation failed with code $LASTEXITCODE." }
    & $executable
    if ($LASTEXITCODE -ne 0) { throw "Core checks failed with code $LASTEXITCODE." }
    if ($Ui -or $GanttOutput) {
        $references = @('System.Drawing.dll', 'System.Windows.Forms.dll', 'Accessibility.dll', 'System.Web.Extensions.dll', 'System.IO.Compression.dll', 'System.Xml.Linq.dll') |
            ForEach-Object { "/r:$_" }
        $appInputs = & (Join-Path $root 'tools\GetAppInputs.ps1') -Compiler $compiler
        $checks = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'ui') -File -Filter '*.cs' |
            Sort-Object Name | ForEach-Object { $_.FullName }
        $main = if ($GanttOutput) { "nondara.GanttSmoke" } else { "nondara.UiSmoke" }
        & $compiler /nologo /target:exe /codepage:65001 /langversion:5 "/main:$main" @references "/out:$executable" @appInputs @checks
        if ($LASTEXITCODE -ne 0) { throw "UI test compilation failed with code $LASTEXITCODE." }
        if ($GanttOutput) { & $executable ([IO.Path]::GetFullPath($GanttOutput)) } else { & $executable }
        if ($LASTEXITCODE -ne 0) { throw "UI check failed with code $LASTEXITCODE." }
    }
} finally {
    if (Test-Path -LiteralPath $executable) { Remove-Item -LiteralPath $executable }
}
