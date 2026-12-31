param(
    [Parameter(Mandatory=$true)][string]$Compiler,
    [Parameter(Mandatory=$true)][string]$Application,
    [Parameter(Mandatory=$true)][string[]]$AppArguments
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = Split-Path -Parent $PSScriptRoot
$output = Split-Path -Parent $Application
$meta = [Diagnostics.FileVersionInfo]::GetVersionInfo($Application)
$name = "$([IO.Path]::GetFileNameWithoutExtension($Application))-$($meta.ProductVersion)-Setup.exe"
$manifest = Join-Path $root 'src\app.manifest'
if (([xml](Get-Content -LiteralPath $manifest -Encoding UTF8 -Raw)).assembly.assemblyIdentity.version -ne $meta.FileVersion) {
    throw 'Product version and Windows application manifest differ.'
}
$work = Join-Path $output ('setup-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $work
$artist = Join-Path $work 'RenderBanner.exe'
$banner = Join-Path $work 'Banner.png'
$payload = Join-Path $work 'Payload.zip'
$digest = Join-Path $work 'Digest.cs'
$candidate = Join-Path $work $name
try {
    $art = @($AppArguments | Where-Object {$_ -notlike '/out:*' -and $_ -notlike '/target:*'})
    & $Compiler /nologo /target:exe /main:nondara.SetupArtwork "/out:$artist" @art (Join-Path $PSScriptRoot 'SetupArtwork.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Failed to compile the installer artwork.' }
    & $artist $banner
    if ($LASTEXITCODE -ne 0) { throw 'Failed to render the installer artwork.' }

    $bundle = [IO.Compression.ZipFile]::Open($payload, 'Create')
    try {
        foreach ($source in $Application, (Join-Path $PSScriptRoot 'Install.ps1'), (Join-Path $PSScriptRoot 'Uninstall.ps1')) {
            $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($bundle, $source, [IO.Path]::GetFileName($source), 'Optimal')
        }
    } finally { $bundle.Dispose() }
    $sha = (Get-FileHash -LiteralPath $payload -Algorithm SHA256).Hash
    [IO.File]::WriteAllText($digest, 'internal static class SetupBuild { internal const string Digest = "' + $sha + '"; }')
    $options = @(
        '/nologo','/target:winexe','/platform:anycpu','/codepage:65001','/langversion:5','/optimize+','/define:SETUP'
        '/reference:System.dll','/reference:System.Core.dll','/reference:System.IO.Compression.dll'
        '/reference:System.Drawing.dll','/reference:System.Windows.Forms.dll'
        "/win32manifest:$manifest", "/win32icon:$(Join-Path $root 'assets\brand\nondara.ico')", "/out:$candidate"
        "/resource:$payload,Payload.zip", "/resource:$banner,Banner.png"
        "/resource:$(Join-Path $root 'LICENSE'),LICENSE"
        (Join-Path $root 'src\VersionInfo.cs')
        (Join-Path $PSScriptRoot 'Setup.cs')
        $digest
    )
    & $Compiler @options
    if ($LASTEXITCODE -ne 0) { throw 'Failed to compile the installer.' }
    $release = Join-Path $output $name
    Move-Item -LiteralPath $candidate -Destination $release -Force
    Write-Host "Built $release"
} finally {
    foreach ($file in $artist,$banner,$payload,$digest,$candidate) {
        if (Test-Path -LiteralPath $file -PathType Leaf) { Remove-Item -LiteralPath $file }
    }
    [IO.Directory]::Delete($work, $false)
}
