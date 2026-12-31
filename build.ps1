param(
    [switch]$Package,
    [switch]$Setup,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist')
)

$ErrorActionPreference = 'Stop'

$frameworkPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath (Join-Path $frameworkPath 'csc.exe'))) {
    $frameworkPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
}
$compiler = Join-Path $frameworkPath 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'The Windows .NET Framework 4.x C# compiler could not be found.'
}

$outputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$null = New-Item -ItemType Directory -Force -Path $outputDirectory
$executable = Join-Path $outputDirectory 'nondara.exe'
$references = @(
    'System.dll'
    'System.Core.dll'
    'System.Drawing.dll'
    'System.Windows.Forms.dll'
    'Accessibility.dll'
    'System.Runtime.Serialization.dll'
    'System.IO.Compression.dll'
    'System.IO.Compression.FileSystem.dll'
    'System.Xml.dll'
    'System.Xml.Linq.dll'
    'System.Web.Extensions.dll'
    'Microsoft.VisualBasic.dll'
)
$arguments = @(
    '/nologo'
    '/target:winexe'
    '/platform:anycpu'
    '/codepage:65001'
    '/langversion:5'
    '/optimize+'
    "/out:$executable"
)
$arguments += $references | ForEach-Object { "/reference:$(Join-Path $frameworkPath $_)" }
$arguments += & (Join-Path $PSScriptRoot 'tools\GetAppInputs.ps1') -Compiler $compiler

& $compiler @arguments
if ($LASTEXITCODE -ne 0) {
    throw "The C# compiler exited with code $LASTEXITCODE."
}
Write-Host "Built $executable"

if ($Setup -or $Package) {
    & (Join-Path $PSScriptRoot 'installer\BuildSetup.ps1') -Compiler $compiler -Application $executable -AppArguments $arguments
}

if ($Package) {
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $version = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($executable).ProductVersion
    $packagePath = Join-Path $outputDirectory "nondara-$version-windows.zip"
    $workingPath = "$packagePath.$([Guid]::NewGuid().ToString('N')).tmp"
    $files = @{
        'nondara.exe' = $executable
        'README.md' = Join-Path $PSScriptRoot 'README.md'
        'LICENSE' = Join-Path $PSScriptRoot 'LICENSE'
        'Preview.cmd' = Join-Path $PSScriptRoot 'installer\Preview.cmd'
        'Install.cmd' = Join-Path $PSScriptRoot 'installer\Install.cmd'
        'Install.ps1' = Join-Path $PSScriptRoot 'installer\Install.ps1'
        'Uninstall.ps1' = Join-Path $PSScriptRoot 'installer\Uninstall.ps1'
        'docs/design.md' = Join-Path $PSScriptRoot 'docs\design.md'
        'docs/guide.md' = Join-Path $PSScriptRoot 'docs\guide.md'
        'docs/development.md' = Join-Path $PSScriptRoot 'docs\development.md'
        'docs/templates/course-template.xlsx' = Join-Path $PSScriptRoot 'docs\templates\course-template.xlsx'
    }
    Copy-Item -LiteralPath $files['Preview.cmd'] -Destination (Join-Path $outputDirectory 'Preview.cmd') -Force
    $media = @{ screenshots = '*.png'; animations = '*.gif' }
    foreach ($folder in $media.Keys) {
        $path = Join-Path $PSScriptRoot "docs\$folder"
        foreach ($item in Get-ChildItem -LiteralPath $path -File -Filter $media[$folder]) {
            $files["docs/$folder/$($item.Name)"] = $item.FullName
        }
    }
    try {
        $archive = [System.IO.Compression.ZipFile]::Open($workingPath, 'Create')
        try {
            foreach ($entry in ($files.Keys | Sort-Object)) {
                $null = [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                    $archive, $files[$entry], $entry, 'Optimal')
            }
        } finally {
            $archive.Dispose()
        }
        Move-Item -LiteralPath $workingPath -Destination $packagePath -Force
        Write-Host "Packaged $packagePath"
    } finally {
        if (Test-Path -LiteralPath $workingPath) {
            Remove-Item -LiteralPath $workingPath
        }
    }
}
