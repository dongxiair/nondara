param([switch]$Ui, [string]$GanttOutput)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
$executable = Join-Path ([System.IO.Path]::GetTempPath()) "nondara-CoreTests-$([Guid]::NewGuid().ToString('N')).exe"
try {
    & $compiler /nologo /target:exe /codepage:65001 /langversion:5 /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.Xml.Linq.dll "/out:$executable" (Join-Path $root 'Core.cs') (Join-Path $root 'StorageMigration.cs') (Join-Path $root 'Preferences.cs') (Join-Path $root 'Courses.cs') (Join-Path $root 'Semester.cs') (Join-Path $root 'CompanionSettings.cs') (Join-Path $root 'DataExchange.cs') (Join-Path $root 'DateEntry.cs') (Join-Path $root 'GanttRange.cs') (Join-Path $root 'Ledger.cs') (Join-Path $root 'Notebooks.cs') (Join-Path $PSScriptRoot 'CoreTests.cs')
    if ($LASTEXITCODE -ne 0) { throw "Test compilation failed with code $LASTEXITCODE." }
    & $executable
    if ($LASTEXITCODE -ne 0) { throw "Core checks failed with code $LASTEXITCODE." }
    if ($Ui -or $GanttOutput) {
        $references = @('System.Drawing.dll', 'System.Windows.Forms.dll', 'Accessibility.dll', 'System.Web.Extensions.dll', 'System.IO.Compression.dll', 'System.Xml.Linq.dll') |
            ForEach-Object { "/r:$_" }
        $petResource = & (Join-Path $root 'assets\CompilePet.ps1') -Root $root -Compiler $compiler
        $sources = Get-ChildItem -LiteralPath $root -Filter '*.cs' -File | ForEach-Object { $_.FullName }
        $main = if ($GanttOutput) { "nondara.GanttSmoke" } else { "nondara.UiSmoke" }
        & $compiler /nologo /target:exe /codepage:65001 /langversion:5 "/main:$main" @references "/out:$executable" "/win32manifest:$(Join-Path $root 'app.manifest')" "/win32icon:$(Join-Path $root 'assets\nondara.ico')" $petResource @sources (Join-Path $PSScriptRoot 'NotebookSmoke.cs') (Join-Path $PSScriptRoot 'GanttSmoke.cs') (Join-Path $PSScriptRoot 'AppearanceSmoke.cs') (Join-Path $PSScriptRoot 'LedgerSmoke.cs') (Join-Path $PSScriptRoot 'LedgerPaint.cs') (Join-Path $PSScriptRoot 'UiSmoke.cs') (Join-Path $PSScriptRoot 'DesktopLayerSmoke.cs')
        if ($LASTEXITCODE -ne 0) { throw "UI test compilation failed with code $LASTEXITCODE." }
        if ($GanttOutput) { & $executable ([IO.Path]::GetFullPath($GanttOutput)) } else { & $executable }
        if ($LASTEXITCODE -ne 0) { throw "UI check failed with code $LASTEXITCODE." }
    }
} finally {
    if (Test-Path -LiteralPath $executable) { Remove-Item -LiteralPath $executable }
}
