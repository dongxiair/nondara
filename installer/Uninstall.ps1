$ErrorActionPreference = 'Stop'

$registrationPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\nondara'
$registration = Get-ItemProperty -LiteralPath $registrationPath -ErrorAction SilentlyContinue
if (-not $registration -or $registration.InstallLocation -ne $PSScriptRoot) {
    throw 'The current folder is not registered as a nondara installation.'
}

$targetPath = Join-Path $PSScriptRoot 'nondara.exe'
if (Test-Path -LiteralPath $targetPath) {
    try {
        Remove-Item -LiteralPath $targetPath
    } catch [IO.IOException] {
        throw 'Exit nondara from the tray before uninstalling.'
    }
}

$shell = New-Object -ComObject WScript.Shell
foreach ($directory in @([Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('DesktopDirectory'))) {
    foreach ($shortcutName in '未央.lnk', 'nondara.lnk') {
        $linkPath = Join-Path $directory $shortcutName
        if ((Test-Path -LiteralPath $linkPath) -and $shell.CreateShortcut($linkPath).TargetPath -eq $targetPath) {
            Remove-Item -LiteralPath $linkPath
        }
    }
}

$runPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$startup = Get-ItemProperty -Path $runPath -Name nondara -ErrorAction SilentlyContinue
if ($startup -and $startup.nondara.StartsWith(('"{0}" ' -f $targetPath), [StringComparison]::OrdinalIgnoreCase)) {
    Remove-ItemProperty -Path $runPath -Name nondara
}
Remove-Item -LiteralPath $registrationPath

$previousPath = Join-Path $PSScriptRoot 'nondara.previous.exe'
if (Test-Path -LiteralPath $previousPath) {
    Remove-Item -LiteralPath $previousPath
}
Remove-Item -LiteralPath $PSCommandPath
Write-Host '已卸载未央，任务数据和备份已保留。'
