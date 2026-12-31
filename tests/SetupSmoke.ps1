param([Parameter(Mandatory=$true)][string]$Release)
$ErrorActionPreference = 'Stop'
$Release = (Resolve-Path -LiteralPath $Release).Path
$root = Split-Path -Parent $PSScriptRoot
$app = Join-Path $Release 'nondara.exe'
$info = [Diagnostics.FileVersionInfo]::GetVersionInfo($app)
$installer = Join-Path $Release "nondara-$($info.ProductVersion)-Setup.exe"
$setupInfo = [Diagnostics.FileVersionInfo]::GetVersionInfo($installer)
if (-not $info.CompanyName -or $info.CompanyName -ne $setupInfo.CompanyName -or
    $info.ProductVersion -ne $setupInfo.ProductVersion -or $info.ProductVersion -match 'preview') {
    throw 'Wrong setup version or publisher.'
}
$id = [Guid]::NewGuid().ToString('N')
$work = Join-Path $Release "test-$id"
$testKeys = "HKCU:\Software\nondaraSetupTest-$id"
$reg = "$testKeys\Uninstall\nondara"
$run = "$testKeys\Run"
$temp = Join-Path $work 'Installer'
$menu = Join-Path $work 'Programs'
$desktop = Join-Path $work 'Desktop'
$parent = Join-Path $work ("App " + $info.ProductName)
$data = Join-Path $work 'My data'
$local = Join-Path $work 'Local'
$link = $info.ProductName + '.lnk'
$flags = [Reflection.BindingFlags]'NonPublic, Static'
$type = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($installer)).GetType('nondara.Setup')
Add-Type -AssemblyName System.Windows.Forms
$formType = $type.Assembly.GetType('nondara.SetupForm')
$form = [Activator]::CreateInstance($formType, $true)
try {
    $private = [Reflection.BindingFlags]'NonPublic, Instance'
    $select = $formType.GetMethod('SelectFolder',$private)
    $field = $formType.GetField('folder',$private).GetValue($form)
    foreach ($choice in 'D:\application','D:\application\','D:\application\nondara','D:\application\nondara\','D:\application\NonDara') {
        $select.Invoke($form,@($choice))
        if ($field.Text -ne 'D:\application\nondara') { throw "Unexpected directory for $choice -> $($field.Text)" }
    }
    $select.Invoke($form,@('D:\'))
    if ($field.Text -cne 'D:\nondara') { throw 'Drive root not preserved.' }
    $select.Invoke($form,@($parent.PSObject.BaseObject))
    $install = $field.Text
    if ($install -cne (Join-Path $parent 'nondara')) { throw 'Wrong generated app directory.' }
    $target = Join-Path $install 'nondara.exe'
    foreach ($leaf in 'NotYet',$info.ProductName) {
        $oldFolder = Join-Path $parent $leaf
        if ($type.GetMethod('UpgradeFolder',$flags).Invoke($null,@($oldFolder.PSObject.BaseObject)) -cne $install) {
            throw 'Old generated install folder still in use.'
        }
    }
    if ($type.GetMethod('UpgradeFolder',$flags).Invoke($null,@($data.PSObject.BaseObject)) -ne $data) {
        throw 'Custom install location changed.'
    }
    Write-Host 'PASS folder picker: D:\application\nondara, drive root and no nested nondara'
} finally { $form.Dispose() }
$shell = New-Object -ComObject WScript.Shell
$utf8 = [Text.UTF8Encoding]::new($true)
if ((Test-Path -LiteralPath $testKeys) -or (Test-Path -LiteralPath $work)) { throw 'Test location exists.' }
try {
    foreach ($dir in $menu,$desktop,$data,$temp,$local) { $null = [IO.Directory]::CreateDirectory($dir) }
    $type.GetMethod('Extract',$flags).Invoke($null,@($temp.PSObject.BaseObject))
    foreach ($name in 'nondara.exe','Install.ps1','Uninstall.ps1') {
        $reference = if ($name -eq 'nondara.exe') { $app } else { Join-Path $root "installer\$name" }
        $copy = Join-Path $temp $name
        if ((Get-FileHash -LiteralPath $copy).Hash -ne (Get-FileHash -LiteralPath $reference).Hash) { throw "Wrong payload: $name" }
    }
    Write-Host "PASS executable, author, version, setup digest and embedded files"

    # Redirect only the shell destinations of the extracted scripts. Never
    # register a test build with Windows or touch existing shortcuts.
    foreach ($name in 'Install.ps1','Uninstall.ps1') {
        $copy = Join-Path $temp $name
        $body = [IO.File]::ReadAllText($copy)
        $body = $body.Replace('HKCU:\Software\Microsoft\Windows\CurrentVersion\', "$testKeys\")
        $body = $body.Replace('$env:LOCALAPPDATA', "'" + $local.Replace("'","''") + "'")
        $body = $body.Replace("[Environment]::GetFolderPath('Programs')", "'" + $menu.Replace("'","''") + "'")
        $body = $body.Replace("[Environment]::GetFolderPath('DesktopDirectory')", "'" + $desktop.Replace("'","''") + "'")
        if ($body.Contains('HKCU:\Software\Microsoft') -or $body.Contains('GetFolderPath(') -or $body.Contains('$env:LOCALAPPDATA') -or !$body.Contains($reg)) {
            throw 'Unable to isolate the installer.'
        }
        [IO.File]::WriteAllText($copy,$body,$utf8)
    }
    $null = New-Item -Path $run -Force
    $null = New-ItemProperty -Path $run -Name Sibling -Value 'unchanged'
    $method = $type.GetMethod('RunInstaller',$flags)
    $method.Invoke($null,@($temp.PSObject.BaseObject,$install.PSObject.BaseObject,$true))
    $record = Get-ItemProperty -LiteralPath $reg
    if ($record.DisplayName -ne $info.ProductName -or $record.DisplayVersion -ne $info.ProductVersion -or
        $record.Publisher -ne $info.CompanyName -or $record.InstallLocation -ne $install -or
        (Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath $app).Hash) { throw 'Failed fresh install.' }
    foreach ($dir in $menu,$desktop) {
        if ($shell.CreateShortcut((Join-Path $dir $link)).TargetPath -ne $target) { throw 'Wrong shortcut.' }
    }
    Write-Host "PASS fresh install, registration, start menu and optional desktop shortcut"
    if ((Get-ItemProperty -LiteralPath $run).nondara) { throw 'Unexpected startup opt-in.' }
    $sentinel = Join-Path $data 'state.json'
    [IO.File]::WriteAllText($sentinel,'keep')
    Set-ItemProperty -LiteralPath $reg -Name DataPath -Value $data
    # Recreate the previous package's registry values, binary name and shortcuts.
    $oldApp = Join-Path $install 'NotYet.exe'
    $oldReg = "$testKeys\Uninstall\NotYet"
    $previousBuild = Join-Path $root 'dist\1.0.0\NotYet.exe'
    Rename-Item -LiteralPath $target -NewName 'NotYet.exe'
    if (Test-Path -LiteralPath $previousBuild) {
        Copy-Item -LiteralPath $previousBuild -Destination $oldApp -Force
    }
    Set-ItemProperty -LiteralPath $reg -Name DisplayVersion -Value '1.0.0'
    Set-ItemProperty -LiteralPath $reg -Name DisplayIcon -Value "$oldApp,0"
    Rename-Item -LiteralPath $reg -NewName NotYet
    $null = New-ItemProperty -Path $run -Name NotYet -Value ('"' + $oldApp + '" --background')
    foreach ($dir in $desktop,$menu) {
        $shortcut = $shell.CreateShortcut((Join-Path $dir $link))
        $shortcut.TargetPath = $oldApp
        $shortcut.Save()
    }
    Rename-Item -LiteralPath (Join-Path $desktop $link) -NewName 'NotYet.lnk'
    $prior = (Get-FileHash -LiteralPath $oldApp).Hash
    $method.Invoke($null,@($temp.PSObject.BaseObject,$install.PSObject.BaseObject,$false))
    if ((Test-Path -LiteralPath $oldApp) -or (Test-Path -LiteralPath $oldReg) -or
        (Get-ItemProperty -LiteralPath $run).NotYet -or (Test-Path -LiteralPath (Join-Path $desktop 'NotYet.lnk'))) {
        throw 'Old launch target or registration still active.'
    }
    foreach ($dir in $desktop,$menu) {
        if ($shell.CreateShortcut((Join-Path $dir $link)).TargetPath -ne $target) { throw 'Stale shortcut.' }
    }
    if ((Get-FileHash -LiteralPath (Join-Path $install 'nondara.previous.exe')).Hash -ne $prior -or
        (Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath $app).Hash -or
        (Get-ItemProperty -LiteralPath $reg).DisplayVersion -ne $info.ProductVersion -or
        (Get-ItemProperty -LiteralPath $reg).DataPath -ne $data -or
        (Get-ItemProperty -LiteralPath $run).nondara -ne ('"' + $target + '" --background --data "' + $data + '"') -or
        $shell.CreateShortcut((Join-Path $menu $link)).Arguments -ne ('--data "' + $data + '"')) { throw 'Failed upgrade.' }
    Write-Host "PASS rebranding upgrade, previous binary, shortcuts, custom data path and startup entry"
    $method.Invoke($null,@($temp.PSObject.BaseObject,$install.PSObject.BaseObject,$false))
    if ((Get-ItemProperty -LiteralPath $reg).DataPath -ne $data) { throw 'Reinstall lost the data directory.' }
    Write-Host "PASS reinstall using the new name"
    # Reproduce the 1.0.2 Run command with an absolute old default. Also check
    # installation from an old automatically generated program directory.
    $legacyDefault = Join-Path $local 'NotYet'
    $default = Join-Path $local 'nondara'
    Set-ItemProperty -LiteralPath $reg -Name DataPath -Value ''
    $method.Invoke($null,@($temp.PSObject.BaseObject,$install.PSObject.BaseObject,$false))
    if ((Get-ItemProperty -LiteralPath $run).nondara -ne ('"' + $target + '" --background --data "' + $data + '"')) {
        throw 'Custom Run-only data directory was lost.'
    }
    Set-ItemProperty -LiteralPath $run -Name nondara -Value ('"' + $target + '" --background --data "' + $legacyDefault + '"')
    $method.Invoke($null,@($temp.PSObject.BaseObject,$install.PSObject.BaseObject,$false))
    if ((Get-ItemProperty -LiteralPath $reg).DataPath -or
        (Get-ItemProperty -LiteralPath $run).nondara -cne ('"' + $target + '" --background')) { throw 'Old Run-only path retained.' }
    Write-Host 'PASS Run-only data paths: preserve custom, clear legacy default'
    $oldGenerated = Join-Path $parent $info.ProductName
    $oldExe = Join-Path $oldGenerated 'nondara.exe'
    $priorRelease = Join-Path $root 'dist\1.0.2\nondara.exe'
    $null = [IO.Directory]::CreateDirectory($oldGenerated)
    Move-Item -LiteralPath $target -Destination $oldExe
    if (Test-Path -LiteralPath $priorRelease) { Copy-Item -LiteralPath $priorRelease -Destination $oldExe -Force }
    foreach ($file in 'nondara.previous.exe','Uninstall.ps1') {
        Move-Item -LiteralPath (Join-Path $install $file) -Destination (Join-Path $oldGenerated $file)
    }
    $oldArg = '--data "' + $legacyDefault + '"'
    Set-ItemProperty -LiteralPath $reg -Name InstallLocation -Value $oldGenerated
    Set-ItemProperty -LiteralPath $reg -Name DataPath -Value ($legacyDefault.ToUpperInvariant() + '\')
    Set-ItemProperty -LiteralPath $run -Name nondara -Value ('"' + $oldExe + '" --background ' + $oldArg)
    foreach ($dir in $desktop,$menu) {
        $shortcut = $shell.CreateShortcut((Join-Path $dir $link))
        $shortcut.TargetPath = $oldExe
        $shortcut.Arguments = $oldArg
        $shortcut.Save()
    }
    $fixture = Join-Path $work 'previous.png'
    $process = Start-Process -FilePath $oldExe -WindowStyle Hidden -PassThru -ArgumentList ('--safe-mode ' + $oldArg + ' --preview "' + $fixture + '"')
    if (!$process.WaitForExit(30000) -or $process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $fixture)) {
        throw 'Could not create previous-version demo data.'
    }
    $snapshot = Join-Path $legacyDefault 'state.json'
    $before = (Get-FileHash -LiteralPath $snapshot).Hash
    $method.Invoke($null,@($temp.PSObject.BaseObject,$install.PSObject.BaseObject,$false))
    $meta = Get-ItemProperty -LiteralPath $reg
    if ($meta.InstallLocation -ne $install -or $meta.DataPath -or
        (Get-ItemProperty -LiteralPath $run).nondara -ne ('"' + $target + '" --background')) { throw 'Stale default/Run command.' }
    foreach ($dir in $desktop,$menu) {
        $shortcut = $shell.CreateShortcut((Join-Path $dir $link))
        if ($shortcut.TargetPath -ne $target -or $shortcut.Arguments -or $shortcut.WorkingDirectory -ne $install -or
            $shortcut.IconLocation -notlike "$target,*") { throw 'Wrong upgraded shortcut.' }
    }
    $program = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes($target)).GetType('nondara.Program')
    $path = $program.GetMethod('ResolveStartupDirectory',$flags).Invoke($null,@($local.PSObject.BaseObject,$legacyDefault.PSObject.BaseObject,$false))
    if ($path -cne $default) { throw 'Runtime kept a legacy default.' }
    $openProfile = $program.GetMethod('OpenProfile',$flags)
    $profile = $openProfile.Invoke($null,@($local.PSObject.BaseObject,$path.PSObject.BaseObject))
    $first = [IO.File]::ReadAllText($snapshot) | ConvertFrom-Json
    $newSnapshot = Join-Path $default 'state.json'
    $second = [IO.File]::ReadAllText($newSnapshot) | ConvertFrom-Json
    if ($profile.DirectoryPath -ne $default -or $profile.Data.Tasks.Count -eq 0 -or $profile.Data.Courses.Count -eq 0 -or
        $first.Payload -cne $second.Payload -or $second.Format -cne 'nondara.State' -or $first.Sha256 -cne $second.Sha256 -or
        $before -ne (Get-FileHash -LiteralPath $snapshot).Hash) { throw 'Previous build migration changed data.' }
    $backup = $profile.Backup($null)
    if ($backup -notlike (Join-Path $default 'Backups\nondara-*.zip')) { throw 'Bad local backup location.' }
    $reopened = $openProfile.Invoke($null,@($local.PSObject.BaseObject,$path.PSObject.BaseObject))
    if (!$reopened.Data.LastBackupUtc -or $reopened.PreviewBackup($backup).Tasks.Count -ne $profile.Data.Tasks.Count) {
        throw 'Reopen or backup failed.'
    }
    Write-Host "PASS previous build profile, app path, Run entry, shortcuts, payload, backup, and restart"
    $picture = Join-Path $work 'dashboard.png'
    $example = Join-Path $work 'Demo'
    $process = Start-Process -FilePath $target -WindowStyle Hidden -PassThru -ArgumentList ('--safe-mode --data "' + $example + '" --preview "' + $picture + '"')
    if (!$process.WaitForExit(30000) -or $process.ExitCode -ne 0 -or !(Test-Path -LiteralPath $picture)) {
        throw 'Installed program could not render the demo.'
    }
    Write-Host "PASS installed application starts, renders its dashboard and exits"
    & (Join-Path $install 'Uninstall.ps1')
    foreach ($path in $reg,$target,(Join-Path $menu $link),(Join-Path $desktop $link),(Join-Path $install 'nondara.previous.exe')) {
        if (Test-Path -LiteralPath $path) { throw "Left behind: $path" }
    }
    if ((Get-ItemProperty -LiteralPath $run).nondara -or (Get-ItemProperty -LiteralPath $run).Sibling -ne 'unchanged' -or
        [IO.File]::ReadAllText($sentinel) -ne 'keep' -or $before -ne (Get-FileHash -LiteralPath $snapshot).Hash -or
        !(Test-Path -LiteralPath $newSnapshot) -or !(Test-Path -LiteralPath $backup)) { throw 'Bad uninstall.' }
    Write-Host "PASS uninstall removes program and shortcuts and preserves data and unrelated settings"
} finally {
    if ($testKeys -eq "HKCU:\Software\nondaraSetupTest-$id" -and (Test-Path -LiteralPath $testKeys)) {
        Remove-Item -LiteralPath $testKeys -Recurse -Force
    }
    if ((Test-Path -LiteralPath $work) -and (Resolve-Path -LiteralPath $work).Path -eq (Join-Path $Release "test-$id") -and
        [IO.Path]::GetDirectoryName($work) -eq $Release) {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}
