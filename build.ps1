$ErrorActionPreference = "Stop"
$projDir = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $projDir

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpfDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"

Write-Host "[1/3] Compiling and running Icon Generator..."
& $csc /nologo /optimize+ /r:System.Drawing.dll /out:"$projDir\GenerateIcon.exe" "$projDir\GenerateIcon.cs"
if ($LASTEXITCODE -ne 0) { throw "Failed to compile GenerateIcon.cs" }

& "$projDir\GenerateIcon.exe" "$projDir\app.ico"
Remove-Item "$projDir\GenerateIcon.exe" -Force -ErrorAction SilentlyContinue

Write-Host "[2/3] Compiling TaskbarCleaner.exe..."
& $csc /nologo /optimize+ /target:winexe `
    /win32icon:"$projDir\app.ico" `
    /r:"$wpfDir\PresentationFramework.dll" `
    /r:"$wpfDir\PresentationCore.dll" `
    /r:"$wpfDir\WindowsBase.dll" `
    /r:System.Xaml.dll `
    /r:System.Drawing.dll `
    /out:"$projDir\TaskbarCleaner.exe" `
    "$projDir\TaskbarCleaner.cs"
if ($LASTEXITCODE -ne 0) { throw "Failed to compile TaskbarCleaner.cs" }

Write-Host "[3/3] Creating Desktop Shortcut..."
$desktop = [Environment]::GetFolderPath("Desktop")
$shortcutPath = Join-Path $desktop "一键清理任务栏.lnk"

$wsh = New-Object -ComObject WScript.Shell
$sc = $wsh.CreateShortcut($shortcutPath)
$sc.TargetPath = "$projDir\TaskbarCleaner.exe"
$sc.WorkingDirectory = $projDir
$sc.IconLocation = "$projDir\app.ico,0"
$sc.Description = "一键清除桌面底下（任务栏）所有正在运行的软件（支持白名单保留）"
$sc.Save()

Write-Host "Done! Shortcut created at: $shortcutPath"
