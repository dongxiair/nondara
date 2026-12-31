param(
    [string]$InstallPath = (Join-Path $env:LOCALAPPDATA 'Programs\nondara'),
    [string]$DataPath,
    [switch]$DesktopShortcut,
    [switch]$StartWithWindows,
    [switch]$NoLaunch
)

$ErrorActionPreference = 'Stop'
$registrationPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\nondara'
$legacyKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\NotYet'
$registration = Get-ItemProperty -LiteralPath $registrationPath -ErrorAction SilentlyContinue
$legacy = Get-ItemProperty -LiteralPath $legacyKey -ErrorAction SilentlyContinue
$existing = if ($registration) { $registration } else { $legacy }
$registeredPath = $null
if ($existing) {
    $registeredPath = [IO.Path]::GetFullPath($existing.InstallLocation).TrimEnd('\')
    $upgradePath = $registeredPath
    if ([IO.Path]::GetFileName($registeredPath) -in 'NotYet','未央') {
        $upgradePath = Join-Path ([IO.Path]::GetDirectoryName($registeredPath)) 'nondara'
    }
    if (-not $PSBoundParameters.ContainsKey('InstallPath')) { $InstallPath = $upgradePath }
    if (-not $PSBoundParameters.ContainsKey('DataPath')) { $DataPath = $existing.DataPath }
}
$installPath = [IO.Path]::GetFullPath($InstallPath).TrimEnd('\')
if ($installPath.Length -lt 3) {
    throw 'Choose a folder for the application files.'
}
if (-not [string]::IsNullOrWhiteSpace($DataPath)) {
    $DataPath = [IO.Path]::GetFullPath($DataPath)
    if ($DataPath.TrimEnd('\') -eq (Join-Path $env:LOCALAPPDATA 'NotYet')) {
        # Do not pin an obsolete default in the registration, shortcuts or Run.
        $DataPath = ''
    }
} else {
    $DataPath = ''
}
$sourcePath = Join-Path $PSScriptRoot 'nondara.exe'
if (-not (Test-Path -LiteralPath $sourcePath -PathType Leaf)) {
    $sourcePath = Join-Path (Split-Path -Parent $PSScriptRoot) 'dist\nondara.exe'
}
if (-not (Test-Path -LiteralPath $sourcePath -PathType Leaf)) {
    throw 'nondara.exe is missing. Extract the complete package or run build.ps1.'
}

if ($existing -and $installPath -eq $registeredPath) { $installPath = $upgradePath }
if ($existing -and $upgradePath -ne $installPath) {
    throw "nondara is already installed in $($existing.InstallLocation). Use the existing location or uninstall it first."
}

$relocate = $existing -and $registeredPath -ne $installPath
$migrate = $legacy -and $legacy.InstallLocation.TrimEnd('\') -eq $registeredPath
$targetPath = Join-Path $installPath 'nondara.exe'
$knownTargets = @($targetPath)
if ($migrate) { $knownTargets += Join-Path $registeredPath 'NotYet.exe' }
if ($relocate -and $registration) { $knownTargets += Join-Path $registeredPath 'nondara.exe' }
if ((Test-Path -LiteralPath $targetPath) -and (-not $registration -or $relocate)) {
    throw "The selected folder already contains nondara.exe. Choose a separate install folder."
}
if ($relocate -and ((Test-Path -LiteralPath (Join-Path $installPath 'Uninstall.ps1')) -or
    (Test-Path -LiteralPath (Join-Path $installPath 'nondara.previous.exe')))) {
    throw "The target folder is already in use: $installPath"
}
$null = New-Item -ItemType Directory -Force -Path $installPath
$candidatePath = Join-Path $installPath "nondara.$([Guid]::NewGuid().ToString('N')).tmp"
try {
    Copy-Item -LiteralPath $sourcePath -Destination $candidatePath
    if (Test-Path -LiteralPath $targetPath) {
        try {
            [IO.File]::Replace($candidatePath, $targetPath, (Join-Path $installPath 'nondara.previous.exe'))
        } catch [IO.IOException] {
            throw "Could not replace nondara.exe. Exit nondara from the tray and retry. $($_.Exception.Message)"
        }
    } else {
        Move-Item -LiteralPath $candidatePath -Destination $targetPath
    }
} finally {
    if (Test-Path -LiteralPath $candidatePath) {
        Remove-Item -LiteralPath $candidatePath
    }
}

$uninstallPath = Join-Path $installPath 'Uninstall.ps1'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Uninstall.ps1') -Destination $uninstallPath -Force
$launchArguments = ''
if ($DataPath) {
    $launchArguments = '--data "' + ($DataPath -replace '(\\+)$', '$1$1') + '"'
}

$shell = New-Object -ComObject WScript.Shell
$startMenuPath = [Environment]::GetFolderPath('Programs')
$desktopPath = [Environment]::GetFolderPath('DesktopDirectory')
$metadata = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($targetPath)
$shortcutName = '未央.lnk'

function Save-NondaraShortcut([string]$directory) {
    $linkPath = Join-Path $directory $shortcutName
    foreach ($oldName in 'nondara.lnk','NotYet.lnk') {
        $oldPath = Join-Path $directory $oldName
        if (-not (Test-Path -LiteralPath $linkPath) -and (Test-Path -LiteralPath $oldPath) -and
            $shell.CreateShortcut($oldPath).TargetPath -in $knownTargets) {
            Rename-Item -LiteralPath $oldPath -NewName $shortcutName
        }
    }
    $link = $shell.CreateShortcut($linkPath)
    if ((Test-Path -LiteralPath $linkPath) -and $link.TargetPath -notin $knownTargets) {
        Write-Warning "A different shortcut already exists at $linkPath."
        return
    }
    $link.TargetPath = $targetPath
    $link.Arguments = $launchArguments
    $link.WorkingDirectory = $installPath
    $link.IconLocation = "$targetPath,0"
    $link.Description = $metadata.ProductName
    $link.Save()
    foreach ($oldName in 'nondara.lnk','NotYet.lnk') {
        $oldPath = Join-Path $directory $oldName
        if ((Test-Path -LiteralPath $oldPath) -and $shell.CreateShortcut($oldPath).TargetPath -in $knownTargets) {
            Remove-Item -LiteralPath $oldPath
        }
    }
}

Save-NondaraShortcut $startMenuPath
if ($DesktopShortcut -or (Test-Path -LiteralPath (Join-Path $desktopPath $shortcutName)) -or
    (Test-Path -LiteralPath (Join-Path $desktopPath 'nondara.lnk')) -or
    (Test-Path -LiteralPath (Join-Path $desktopPath 'NotYet.lnk'))) {
    Save-NondaraShortcut $desktopPath
}

$runPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$startup = Get-ItemProperty -LiteralPath $runPath -ErrorAction SilentlyContinue
function Test-NondaraStartup([string]$command) {
    return $command -match '^"([^"]+)"(?:\s|$)' -and $Matches[1] -in $knownTargets
}
$migrateStartup = Test-NondaraStartup $startup.NotYet
$currentStartup = Test-NondaraStartup $startup.nondara
if ($StartWithWindows -or $migrateStartup -or $currentStartup) {
    if (-not (Test-Path -LiteralPath $runPath)) { $null = New-Item -Path $runPath -Force }
    $startupArguments = $launchArguments
    $oldCommand = if ($currentStartup) { $startup.nondara } else { $startup.NotYet }
    # A portable profile can have its own Run argument without an installation DataPath.
    if (-not $DataPath -and -not $PSBoundParameters.ContainsKey('DataPath') -and
        $oldCommand -match ' --data "([^"]+)"$' -and
        [IO.Path]::GetFullPath($Matches[1]).TrimEnd('\') -notin @((Join-Path $env:LOCALAPPDATA 'NotYet'), (Join-Path $env:LOCALAPPDATA 'nondara'))) {
        $startupArguments = '--data "' + $Matches[1] + '"'
    }
    $startupCommand = ('"{0}" --background {1}' -f $targetPath, $startupArguments).TrimEnd()
    $null = New-ItemProperty -Path $runPath -Name nondara -Value $startupCommand -Force
    if ($migrateStartup) { Remove-ItemProperty -LiteralPath $runPath -Name NotYet }
}

if (-not $registration) { $null = New-Item -Path $registrationPath -Force }
$properties = @{
    DisplayName = $metadata.ProductName
    DisplayVersion = $metadata.ProductVersion
    Publisher = $metadata.CompanyName
    DisplayIcon = "$targetPath,0"
    InstallLocation = $installPath
    DataPath = [string]$DataPath
    UninstallString = ('powershell.exe -NoProfile -ExecutionPolicy Bypass -File "{0}"' -f $uninstallPath)
}
foreach ($key in $properties.Keys) {
    $null = New-ItemProperty -Path $registrationPath -Name $key -Value $properties[$key] -Force
}
$null = New-ItemProperty -Path $registrationPath -Name NoModify -PropertyType DWord -Value 1 -Force
$null = New-ItemProperty -Path $registrationPath -Name NoRepair -PropertyType DWord -Value 1 -Force
if ($migrate -or $relocate) {
    # Retire only the old executable in the registered directory after the new
    # launcher, shortcuts and uninstall entry have all been written.
    $previous = Join-Path $installPath 'nondara.previous.exe'
    foreach ($oldTarget in $knownTargets) {
        if ($oldTarget -ne $targetPath -and (Test-Path -LiteralPath $oldTarget -PathType Leaf) -and
            -not (Test-Path -LiteralPath $previous)) {
            Move-Item -LiteralPath $oldTarget -Destination $previous
        }
    }
    if ($migrate) { Remove-Item -LiteralPath $legacyKey }
}
Write-Host "已将未央安装到 $installPath"

if (-not $NoLaunch) {
    if ($launchArguments) {
        Start-Process -FilePath $targetPath -ArgumentList $launchArguments
    } else {
        Start-Process -FilePath $targetPath
    }
}
