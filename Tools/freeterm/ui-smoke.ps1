<#
.SYNOPSIS
  Starts a built Freeterm, clicks through the main toolbar and saves screenshots.
  Runs on the CI runner so every build can be looked at without a person's PC.
.PARAMETER AppDir
  Folder that holds the built executable.
.PARAMETER OutDir
  Folder the screenshots and the log are written to.
#>
param(
    [Parameter(Mandatory = $true)][string]$AppDir,
    [Parameter(Mandatory = $true)][string]$OutDir
)

$ErrorActionPreference = 'Continue'
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$log = Join-Path $OutDir 'ui-smoke.log'
function Log([string]$message) {
    $line = "[{0:HH:mm:ss}] {1}" -f (Get-Date), $message
    Write-Host $line
    Add-Content -Path $log -Value $line
}

Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class FtNative {
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
}
'@
[FtNative]::SetProcessDPIAware() | Out-Null

function Save-Screen([string]$name) {
    $bounds = [System.Windows.Forms.SystemInformation]::VirtualScreen
    $bitmap = New-Object System.Drawing.Bitmap $bounds.Width, $bounds.Height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size)
        $path = Join-Path $OutDir "$name.png"
        $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
        Log "screenshot $name.png ($($bounds.Width)x$($bounds.Height))"
    } catch {
        Log "screenshot $name failed: $_"
    } finally {
        $graphics.Dispose(); $bitmap.Dispose()
    }
}

function Find-Element($root, [string]$name) {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)
    return $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
}

function Click-Element($root, [string]$name, [switch]$HoverOnly) {
    $element = Find-Element $root $name
    if ($null -eq $element) { Log "element '$name' NOT FOUND"; return $false }
    $rect = $element.Current.BoundingRectangle
    if ($rect.IsEmpty) { Log "element '$name' has no bounds"; return $false }
    $x = [int]($rect.X + $rect.Width / 2); $y = [int]($rect.Y + $rect.Height / 2)
    Log ("element '{0}' at {1},{2} size {3}x{4}" -f $name, [int]$rect.X, [int]$rect.Y, [int]$rect.Width, [int]$rect.Height)
    [FtNative]::SetCursorPos($x, $y) | Out-Null
    Start-Sleep -Milliseconds 400
    if (-not $HoverOnly) {
        [FtNative]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
        [FtNative]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
    }
    Start-Sleep -Milliseconds 1200
    return $true
}

try { Set-DisplayResolution -Width 1600 -Height 900 -Force | Out-Null; Log 'resolution set to 1600x900' }
catch { Log "could not change resolution: $_" }

$exe = Join-Path $AppDir 'mRemoteNG.exe'
if (-not (Test-Path $exe)) { Log "executable not found at $exe"; exit 1 }

Log "starting $exe"
$process = Start-Process -FilePath $exe -WorkingDirectory $AppDir -PassThru
$deadline = (Get-Date).AddSeconds(90)
while ((Get-Date) -lt $deadline) {
    Start-Sleep -Seconds 3
    $process.Refresh()
    if ($process.HasExited) { Log "process exited early with code $($process.ExitCode)"; break }
    if ($process.MainWindowHandle -ne [IntPtr]::Zero -and $process.MainWindowTitle) { break }
}
Start-Sleep -Seconds 8
$process.Refresh()
Log "main window: handle=$($process.MainWindowHandle) title='$($process.MainWindowTitle)'"
Save-Screen '01-startup'

if ($process.HasExited -or $process.MainWindowHandle -eq [IntPtr]::Zero) {
    Log 'no main window; stopping here'
    Get-Process | Where-Object { $_.MainWindowTitle } | ForEach-Object { Log "window: $($_.ProcessName) '$($_.MainWindowTitle)'" }
    if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force }
    exit 1
}

[FtNative]::ShowWindow($process.MainWindowHandle, 3) | Out-Null   # maximize
[FtNative]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
Start-Sleep -Seconds 3
Save-Screen '02-maximized'

$root = [System.Windows.Automation.AutomationElement]::FromHandle($process.MainWindowHandle)

# The runner's interface language is English, so these are the English labels.
$failures = 0
if (-not (Click-Element $root 'Tools' -HoverOnly)) { $failures++ }
Save-Screen '03-hover-tools'
if (-not (Click-Element $root 'Tools')) { $failures++ }
Save-Screen '04-tools-menu'
[System.Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep -Milliseconds 600

if (-not (Click-Element $root 'Session')) { $failures++ }
Start-Sleep -Seconds 2
Save-Screen '05-session-dialog-ssh'
$desktop = [System.Windows.Automation.AutomationElement]::RootElement
$dialogCondition = New-Object System.Windows.Automation.PropertyCondition(
    [System.Windows.Automation.AutomationElement]::NameProperty, 'New session')
$dialog = $desktop.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $dialogCondition)
if ($null -eq $dialog) {
    Log "session dialog NOT FOUND"; $failures++
} else {
    if (-not (Click-Element $dialog 'Terminal')) { $failures++ }
    Save-Screen '05a-session-dialog-terminal'
    if (-not (Click-Element $dialog 'Network')) { $failures++ }
    Save-Screen '05b-session-dialog-network'
    if (-not (Click-Element $dialog 'Bookmark')) { $failures++ }
    Save-Screen '05c-session-dialog-bookmark'
    if (-not (Click-Element $dialog 'RDP')) { $failures++ }
    Save-Screen '05d-session-dialog-rdp'
    if (-not (Click-Element $dialog 'OK')) { $failures++ }
    Save-Screen '05e-session-dialog-validation'
    if (-not (Click-Element $dialog 'Cancel')) { $failures++ }
    Start-Sleep -Seconds 1
}

if (-not (Click-Element $root 'Files')) { $failures++ }
Save-Screen '05f-file-panel'

if (-not (Click-Element $root 'MultiExec')) { $failures++ }
Save-Screen '06-multiexec'

if (-not (Click-Element $root 'Settings')) { $failures++ }
Start-Sleep -Seconds 2
Save-Screen '07-settings'

Log "toolbar elements missing or unclickable: $failures"
$process.Refresh()
if ($process.HasExited) { Log "process died during the test, exit code $($process.ExitCode)"; exit 1 }
Stop-Process -Id $process.Id -Force
Log 'done'
if ($failures -gt 0) { exit 2 }
exit 0
