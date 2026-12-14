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
    [DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string className, string title);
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

$exe = Join-Path $AppDir 'Freeterm.exe'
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

if (-not (Click-Element $root 'Sftp tab')) { $failures++ }
Save-Screen '05f-file-panel'

if (-not (Click-Element $root 'MultiExec')) { $failures++ }
Save-Screen '06-multiexec'

if (-not (Click-Element $root 'Settings')) { $failures++ }
Start-Sleep -Seconds 2
Save-Screen '07-settings'
[System.Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep -Milliseconds 800
# The settings window is modal: if Escape did not reach it, close it, or nothing else can be clicked.
$leftOpen = $desktop.FindFirst([System.Windows.Automation.TreeScope]::Descendants,
    (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, 'Freeterm configuration')))
if ($null -ne $leftOpen) {
    Log 'settings window still open after Escape; closing it'
    try { $leftOpen.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch { Log "closing settings failed: $_"; $failures++ }
}

# End to end: create a session for the runner's own SSH server, connect and look at the file panel.
function Set-EditValue($root, [string]$name, [string]$value) {
    $condition = New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)),
        (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Edit)))
    $element = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
    if ($null -eq $element) { Log "edit '$name' NOT FOUND"; return $false }
    try {
        $pattern = $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
        $pattern.SetValue($value)
        Log "edit '$name' set"
        return $true
    } catch { Log "edit '$name' could not be set: $_"; return $false }
}

function DoubleClick-Element($root, [string]$name) {
    $element = Find-Element $root $name
    if ($null -eq $element) { Log "element '$name' NOT FOUND"; return $false }
    $rect = $element.Current.BoundingRectangle
    $x = [int]($rect.X + [Math]::Min($rect.Width / 2, 40)); $y = [int]($rect.Y + $rect.Height / 2)
    Log ("double click '{0}' at {1},{2}" -f $name, $x, $y)
    [FtNative]::SetCursorPos($x, $y) | Out-Null
    Start-Sleep -Milliseconds 300
    foreach ($i in 1..2) {
        [FtNative]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
        [FtNative]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
        Start-Sleep -Milliseconds 80
    }
    return $true
}

if ($env:FREETERM_SFTP_HOST -and $env:FREETERM_SFTP_USER -and $env:FREETERM_SFTP_KEY) {
    Log "end-to-end connection test against $($env:FREETERM_SFTP_HOST) as $($env:FREETERM_SFTP_USER)"
    if (-not (Click-Element $root 'Sessions tab')) { $failures++ }
    if (-not (Click-Element $root 'Session')) { $failures++ }
    Start-Sleep -Seconds 2
    $dialog = $desktop.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $dialogCondition)
    if ($null -eq $dialog) { Log 'session dialog NOT FOUND (e2e)'; $failures++ }
    else {
        if (-not (Set-EditValue $dialog 'Remote host' $env:FREETERM_SFTP_HOST)) { $failures++ }
        if (-not (Set-EditValue $dialog 'Username' $env:FREETERM_SFTP_USER)) { $failures++ }
        if (-not (Set-EditValue $dialog 'Private key' $env:FREETERM_SFTP_KEY)) { $failures++ }
        # New sessions use Freeterm's own terminal; this one is for the PuTTY tests, so it is unticked.
        if (-not (Click-Element $dialog 'Terminal')) { $failures++ }
        if (-not (Click-Element $dialog "Use Freeterm's own terminal (zoom and colours)")) { $failures++ }
        Save-Screen '08-e2e-dialog-filled'
        if (-not (Click-Element $dialog 'OK')) { $failures++ }
        Start-Sleep -Seconds 2
        Save-Screen '09-e2e-session-saved'

        $sessionName = "$($env:FREETERM_SFTP_HOST) ($($env:FREETERM_SFTP_USER))"
        if (-not (DoubleClick-Element $root $sessionName)) { $failures++ }
        Start-Sleep -Seconds 6
        Save-Screen '10-e2e-connecting'

        # PuTTY asks to trust a server it has not seen before. Its window belongs to the embedded
        # terminal, so it is looked for among all windows, not only the top-level ones.
        function Find-Window([string]$title) {
            foreach ($window in $desktop.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)))) {
                if ($window.Current.Name -like $title) { return $window }
            }
            return $null
        }
        $alertHandle = [FtNative]::FindWindow([NullString]::Value, 'PuTTY Security Alert')
        if ($alertHandle -ne [IntPtr]::Zero) {
            Log "host key prompt found (window $alertHandle)"
            [FtNative]::SetForegroundWindow($alertHandle) | Out-Null
            Start-Sleep -Milliseconds 500
            [System.Windows.Forms.SendKeys]::SendWait('%a')
            Start-Sleep -Seconds 6
        } else { Log 'no host key prompt seen' }
        Save-Screen '11-e2e-connected'
        Start-Sleep -Seconds 6
        Save-Screen '12-e2e-file-panel'

        # Macros: record a command typed in the terminal, save it and play it back.
        if (-not (Click-Element $root 'Macros tab')) { $failures++ }
        Save-Screen '13-macros-panel'
        if (Click-Element $root 'Record new macro') {
            Start-Sleep -Seconds 1
            [System.Windows.Forms.SendKeys]::SendWait('echo freeterm-macro-ok{ENTER}')
            Start-Sleep -Seconds 2
            Save-Screen '14-macro-recording'
            if (-not (Click-Element $root 'Stop recording')) { $failures++ }
            Start-Sleep -Seconds 1
            $saveDialog = Find-Window 'Save macro'
            if ($null -eq $saveDialog) { Log 'save macro dialog NOT FOUND (nothing recorded?)'; $failures++ }
            else {
                Save-Screen '15-macro-save'
                if (-not (Click-Element $saveDialog 'OK')) { [System.Windows.Forms.SendKeys]::SendWait('{ENTER}') }
                Start-Sleep -Seconds 1
                if (-not (DoubleClick-Element $root 'Macro')) { $failures++ }
                Start-Sleep -Seconds 3
                Save-Screen '16-macro-played'
            }
        } else { $failures++ }
        $macroFile = Join-Path $AppDir 'freeterm_macros.json'
        if (Test-Path $macroFile) { Log "saved macros: $(Get-Content $macroFile -Raw)" } else { Log 'no macros file was written' }

        # Tools: open the menu and one tool window of each kind.
        # The vertical tabs: each one shows its panel; a second click folds the side pane away.
        foreach ($tab in @('Sessions', 'Tools', 'Macros', 'Properties', 'Sftp')) {
            if (-not (Click-Element $root "$tab tab")) { $failures++ }
            Save-Screen ("16-rail-" + $tab.ToLower())
        }
        if (-not (Click-Element $root 'Sftp tab')) { $failures++ }
        Save-Screen '16-rail-folded'
        if (-not (Click-Element $root 'Macros tab')) { $failures++ }

        function Click-Visible([string]$name) {
            $condition = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
            foreach ($element in $desktop.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)) {
                $rect = $element.Current.BoundingRectangle
                if ($rect.IsEmpty -or $element.Current.IsOffscreen) { continue }
                Log ("visible element '{0}' at {1},{2}" -f $name, [int]$rect.X, [int]$rect.Y)
                [FtNative]::SetCursorPos([int]($rect.X + $rect.Width / 2), [int]($rect.Y + $rect.Height / 2)) | Out-Null
                Start-Sleep -Milliseconds 400
                [FtNative]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
                [FtNative]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
                Start-Sleep -Milliseconds 1200
                return $true
            }
            Log "visible element '$name' NOT FOUND"
            return $false
        }
        # The toolbar's new menus and windows.
        foreach ($menu in @('Sessions', 'View', 'Split')) {
            if (-not (Click-Element $root $menu)) { $failures++ }
            Save-Screen ("16-menu-" + $menu.ToLower())
            [System.Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep -Milliseconds 600
        }
        if (-not (Click-Element $root 'View')) { $failures++ }
        if (-not (Click-Visible 'Small buttons')) { $failures++ }
        Save-Screen '16-view-small-buttons'
        if (-not (Click-Element $root 'View')) { $failures++ }
        if (-not (Click-Visible 'Put sidebar on the right')) { $failures++ }
        Save-Screen '16-view-sidebar-right'
        if (-not (Click-Element $root 'View')) { $failures++ }
        if (-not (Click-Visible 'Put sidebar on the left')) { $failures++ }
        if (-not (Click-Element $root 'View')) { $failures++ }
        if (-not (Click-Visible 'Standard buttons with captions')) { $failures++ }
        if (Click-Element $root 'Servers') {
            Start-Sleep -Seconds 2
            $serversWindow = Find-Window 'Servers'
            if ($null -eq $serversWindow) { Log 'servers window NOT FOUND'; $failures++ }
            else {
                if (-not (Click-Element $serversWindow 'HTTP Start')) { $failures++ }
                Start-Sleep -Seconds 2
                try { Log ("http server answered: " + (Invoke-WebRequest -Uri 'http://127.0.0.1:8080/' -UseBasicParsing -TimeoutSec 10).StatusCode) }
                catch { Log "http server did NOT answer: $_"; $failures++ }
                Save-Screen '16-servers'
                if (-not (Click-Element $serversWindow 'HTTP Stop')) { $failures++ }
                try { $serversWindow.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch { Log "closing servers failed: $_" }
            }
        } else { $failures++ }
        if (Click-Element $root 'Tunneling') {
            Start-Sleep -Seconds 2
            $tunnelWindow = Find-Window '*SSH tunnels*'
            if ($null -eq $tunnelWindow) { Log 'tunnels window NOT FOUND'; $failures++ }
            else { try { $tunnelWindow.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch { Log "closing tunnels failed: $_" } }
        } else { $failures++ }

        $shot = 17
        foreach ($tool in @('ASCII table', 'Running processes', 'Open network ports', 'SSH key generator', 'SSH tunnels (port forwarding)', 'Text editor', 'Compare files and folders', 'Network packets capture', 'Tools panel')) {
            if (-not (Click-Element $root 'Tools')) { $failures++; continue }
            if ($shot -eq 17) { Save-Screen '17-tools-menu' }
            if (-not (Click-Visible $tool)) { $failures++; [System.Windows.Forms.SendKeys]::SendWait('{ESC}'); continue }
            Start-Sleep -Seconds 3
            $shot++
            Save-Screen ("$shot-tool-" + ($tool -replace '[^A-Za-z]+', '-').ToLower())
            if ($tool -eq 'Tools panel') { continue }
            $toolWindow = Find-Window "*$tool*"
            if ($null -eq $toolWindow) { Log "tool window '$tool' NOT FOUND"; $failures++ }
            else {
                try { $toolWindow.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() }
                catch { Log "closing '$tool' failed: $_" }
                Start-Sleep -Seconds 1
            }
        }

        # A second session that logs in with a saved user and password (a throwaway account with a
        # made-up password created by the workflow). The password is never written to this log.
        if ($env:FREETERM_PW_USER -and $env:FREETERM_PW_PASS) {
            Log "password login test as $($env:FREETERM_PW_USER)"
            if (-not (Click-Element $root 'Sessions tab')) { $failures++ }
            if (-not (Click-Element $root 'Session')) { $failures++ }
            Start-Sleep -Seconds 2
            $dialog = $desktop.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $dialogCondition)
            if ($null -eq $dialog) { Log 'session dialog NOT FOUND (password login)'; $failures++ }
            else {
                if (-not (Set-EditValue $dialog 'Remote host' $env:FREETERM_SFTP_HOST)) { $failures++ }
                if (-not (Set-EditValue $dialog 'Username' $env:FREETERM_PW_USER)) { $failures++ }
                if (-not (Set-EditValue $dialog 'Password' $env:FREETERM_PW_PASS)) { $failures++ }
                if (-not (Click-Element $dialog 'Terminal')) { $failures++ }
                if (-not (Click-Element $dialog "Use Freeterm's own terminal (zoom and colours)")) { $failures++ }
                if (-not (Click-Element $dialog 'OK')) { $failures++ }
                Start-Sleep -Seconds 1
                Save-Screen '30-password-policy-ask'
                # The default policy asks before keeping a typed password.
                if (-not (Click-Visible 'Yes')) { $failures++ }
                Start-Sleep -Seconds 2
                if (-not (DoubleClick-Element $root "$($env:FREETERM_SFTP_HOST) ($($env:FREETERM_PW_USER))")) { $failures++ }
                Start-Sleep -Seconds 25
                Save-Screen '31-password-login'
                # What the SSH server made of the login, so a refused account can be told from a Freeterm fault.
                try {
                    Get-WinEvent -LogName 'OpenSSH/Operational' -MaxEvents 60 -ErrorAction Stop |
                        Where-Object { $_.Message -match $env:FREETERM_PW_USER } | Select-Object -First 6 |
                        ForEach-Object { Log ("sshd: " + ($_.Message -replace '\s+', ' ')) }
                } catch { Log "sshd events not readable: $_" }
            }
        } else { Log 'no test account: password login test skipped' }

        # Freeterm's own terminal: a session that uses it, a command typed into it, and proof that
        # the command ran on the server (it leaves a file in the user's home folder).
        $proof = Join-Path $env:USERPROFILE 'ft-own-terminal.txt'
        Remove-Item $proof -ErrorAction SilentlyContinue
        if (-not (Click-Element $root 'Sessions tab')) { $failures++ }
        if (-not (Click-Element $root 'Session')) { $failures++ }
        Start-Sleep -Seconds 2
        $dialog = $desktop.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $dialogCondition)
        if ($null -eq $dialog) { Log 'session dialog NOT FOUND (own terminal)'; $failures++ }
        else {
            if (-not (Set-EditValue $dialog 'Remote host' $env:FREETERM_SFTP_HOST)) { $failures++ }
            if (-not (Set-EditValue $dialog 'Username' $env:FREETERM_SFTP_USER)) { $failures++ }
            if (-not (Set-EditValue $dialog 'Private key' $env:FREETERM_SFTP_KEY)) { $failures++ }
            # Nothing to tick: a new SSH session uses the own terminal.
            if (-not (Click-Element $dialog 'Terminal')) { $failures++ }
            Save-Screen '35-own-terminal-option'
            if (-not (Click-Element $dialog 'Bookmark')) { $failures++ }
            if (-not (Set-EditValue $dialog 'Session name' 'own-terminal')) { $failures++ }
            if (-not (Click-Element $dialog 'OK')) { $failures++ }
            Start-Sleep -Seconds 2
            if (-not (DoubleClick-Element $root 'own-terminal')) { $failures++ }
            Start-Sleep -Seconds 10
            Save-Screen '36-own-terminal-connected'
            # The terminal is clicked by position: it fills the area right of the side pane.
            $main = $root.Current.BoundingRectangle
            [FtNative]::SetCursorPos([int]($main.X + $main.Width * 0.65), [int]($main.Y + $main.Height * 0.55)) | Out-Null
            Start-Sleep -Milliseconds 400
            [FtNative]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
            [FtNative]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
            Start-Sleep -Milliseconds 800
            if ($true) {
                [System.Windows.Forms.SendKeys]::SendWait('echo own-terminal-ok>ft-own-terminal.txt{ENTER}')
                Start-Sleep -Seconds 2
                [System.Windows.Forms.SendKeys]::SendWait('dir{ENTER}')
                Start-Sleep -Seconds 3
                Save-Screen '37-own-terminal-typed'
                # Highlighting: words the server sends without colour. Then zoom in three steps with
                # Ctrl + wheel and ask the server for its idea of the size, which must have shrunk.
                [System.Windows.Forms.SendKeys]::SendWait('cls{ENTER}echo error warning info OK True False 10.95.1.20 00:1a:2b:3c:4d:5e{ENTER}')
                Start-Sleep -Seconds 2
                Save-Screen '38-own-terminal-highlight'
                [FtNative]::keybd_event(0x11, 0, 0, [UIntPtr]::Zero)
                foreach ($i in 1..3) { [FtNative]::mouse_event(0x0800, 0, 0, 120, [UIntPtr]::Zero); Start-Sleep -Milliseconds 300 }
                [FtNative]::keybd_event(0x11, 0, 2, [UIntPtr]::Zero)
                Start-Sleep -Seconds 1
                [System.Windows.Forms.SendKeys]::SendWait('mode con{ENTER}')
                Start-Sleep -Seconds 2
                Save-Screen '39-own-terminal-zoomed'
                # Control keys belong to the program in the terminal. Ctrl+C must stop a command that
                # never ends by itself (what is typed next only runs if it did), and Ctrl+O must reach
                # the server instead of opening Freeterm's "open connection file" dialog.
                $ctrlProof = Join-Path $env:USERPROFILE 'ft-ctrl-c.txt'
                Remove-Item $ctrlProof -ErrorAction SilentlyContinue
                [System.Windows.Forms.SendKeys]::SendWait('ping -t 127.0.0.1{ENTER}')
                Start-Sleep -Seconds 3
                [System.Windows.Forms.SendKeys]::SendWait('^c')
                Start-Sleep -Seconds 2
                [System.Windows.Forms.SendKeys]::SendWait('echo ctrl-c-ok>ft-ctrl-c.txt{ENTER}')
                Start-Sleep -Seconds 2
                Save-Screen '39b-own-terminal-ctrl-c'
                if ((Test-Path $ctrlProof) -and ((Get-Content $ctrlProof -Raw) -match 'ctrl-c-ok')) { Log 'own terminal: Ctrl+C stopped the running command' }
                else { Log 'own terminal: Ctrl+C did NOT stop the running command'; $failures++ }
                [System.Windows.Forms.SendKeys]::SendWait('^o')
                Start-Sleep -Seconds 2
                Save-Screen '39c-own-terminal-ctrl-o'
                $fileDialog = $root.FindFirst([System.Windows.Automation.TreeScope]::Children, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ClassNameProperty, '#32770')))
                if ($null -eq $fileDialog) { Log 'own terminal: Ctrl+O went to the terminal' }
                else { Log 'own terminal: Ctrl+O opened a Freeterm dialog instead of reaching the terminal'; $failures++ }
                [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
                Start-Sleep -Milliseconds 800
                if ((Test-Path $proof) -and ((Get-Content $proof -Raw) -match 'own-terminal-ok')) { Log 'own terminal: the typed command ran on the server' }
                else { Log 'own terminal: the typed command did NOT run'; $failures++ }
            } else { $failures++ }
        }

        # The settings window: every tab, then hide a toolbar button, see it gone, and restore it.
        if (Click-Element $root 'Settings') {
            Start-Sleep -Seconds 2
            $settings = Find-Window 'Freeterm configuration'
            if ($null -eq $settings) { Log 'settings window NOT FOUND'; $failures++ }
            else {
                foreach ($tab in @('General', 'Terminal', 'X11', 'SSH', 'Display', 'Toolbar', 'Misc')) {
                    if (-not (Click-Element $settings $tab)) { $failures++ }
                    Save-Screen ("40-settings-" + $tab.ToLower())
                }
                if (-not (Click-Element $settings 'SSH')) { $failures++ }
                if (-not (Set-EditValue $settings 'SSH keepalive, in seconds (0 = off)' '45')) { Log 'keepalive not settable through automation (not counted)' }
                if (-not (Click-Element $settings 'Toolbar')) { $failures++ }
                if (-not (Click-Element $settings 'Servers')) { $failures++ }
                Save-Screen '41-settings-toolbar-servers-unticked'
                if (-not (Click-Element $settings 'OK')) { $failures++ }
                Start-Sleep -Seconds 2
                Save-Screen '42-toolbar-without-servers'
                if ($null -ne (Find-Element $root 'Servers')) { Log 'the Servers button is still on the bar after hiding it'; $failures++ }
                $settingsFile = Join-Path $AppDir 'freeterm_settings.json'
                if (Test-Path $settingsFile) { Log "saved settings: $((Get-Content $settingsFile -Raw) -replace '\s+', ' ')" } else { Log 'no settings file was written'; $failures++ }
                $defaults = Get-ItemProperty -Path 'HKCU:\Software\SimonTatham\PuTTY\Sessions\Freeterm-Default' -ErrorAction SilentlyContinue
                if ($null -eq $defaults) { Log 'terminal defaults session NOT written'; $failures++ } else { Log "terminal defaults: font '$($defaults.Font)' $($defaults.FontHeight), keepalive $($defaults.PingIntervalSecs) s" }

                if (Click-Element $root 'Settings') {
                    Start-Sleep -Seconds 2
                    $settings = Find-Window 'Freeterm configuration'
                    if ($null -eq $settings) { Log 'settings window NOT FOUND (second time)'; $failures++ }
                    else {
                        if (-not (Click-Element $settings 'Toolbar')) { $failures++ }
                        if (-not (Click-Element $settings 'Restore defaults')) { $failures++ }
                        if (-not (Click-Element $settings 'OK')) { $failures++ }
                        Start-Sleep -Seconds 2
                        if ($null -eq (Find-Element $root 'Servers')) { Log 'the Servers button did NOT come back'; $failures++ }
                        Save-Screen '43-toolbar-restored'
                    }
                } else { $failures++ }
            }
        } else { $failures++ }

        # Passwords management: the list (passwords hidden), the master password dialog, and the
        # refusal to show anything while no master password is set.
        if ((Click-Element $root 'Tools') -and (Click-Visible 'Passwords management')) {
            Start-Sleep -Seconds 2
            Save-Screen '32-passwords-management'
            $passwords = Find-Window 'Passwords management'
            if ($null -eq $passwords) { Log 'passwords window NOT FOUND'; $failures++ }
            else {
                if (Click-Element $passwords 'Set master password…') {
                    Start-Sleep -Seconds 1
                    Save-Screen '33-master-password-dialog'
                    $master = Find-Window 'Set master password'
                    if ($null -eq $master) { Log 'master password dialog NOT FOUND'; $failures++ }
                    elseif (-not (Click-Element $master 'Cancel')) { $failures++ }
                } else { $failures++ }
                if ($env:FREETERM_PW_USER) {
                    if (-not (Click-Element $passwords 'Show passwords')) { $failures++ }
                    Start-Sleep -Seconds 1
                    Save-Screen '34-passwords-need-master'
                    if (-not (Click-Visible 'No')) { $failures++ }
                    Start-Sleep -Seconds 1
                    if ($null -ne (Find-Element $passwords 'Hide passwords')) { Log 'passwords were shown WITHOUT a master password'; $failures++ }
                }
                try { $passwords.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch { Log "closing passwords failed: $_" }
            }
        } else { $failures++ }

        # A dropped connection. Every SSH connection of the test server is cut; the own terminal
        # (the tab in front) must say so and connect again with R, and close its tab with Enter.
        # The PuTTY tab that comes to the front then must show its strip and reconnect with R too.
        function Drop-SshConnections {
            $all = @(Get-CimInstance Win32_Process | Where-Object { $_.Name -in 'sshd.exe', 'sshd-session.exe', 'sshd-auth.exe' })
            $ids = $all.ProcessId
            $sessions = @($all | Where-Object { $_.Name -ne 'sshd.exe' -or $ids -contains $_.ParentProcessId })
            foreach ($session in $sessions) { Stop-Process -Id $session.ProcessId -Force -ErrorAction SilentlyContinue }
            Log "dropped $($sessions.Count) SSH connection process(es)"
            Start-Sleep -Seconds 6
            # Each PuTTY that lost its connection says so in a box of its own.
            foreach ($i in 1..6) {
                $box = [FtNative]::FindWindow([NullString]::Value, 'PuTTY Fatal Error')
                if ($box -eq [IntPtr]::Zero) { break }
                [FtNative]::SetForegroundWindow($box) | Out-Null
                Start-Sleep -Milliseconds 500
                [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
                Start-Sleep -Seconds 1
                Log 'dismissed a PuTTY error box'
            }
            Start-Sleep -Seconds 2
        }
        function Click-Terminal {
            [FtNative]::SetForegroundWindow($process.MainWindowHandle) | Out-Null
            $main = $root.Current.BoundingRectangle
            [FtNative]::SetCursorPos([int]($main.X + $main.Width * 0.65), [int]($main.Y + $main.Height * 0.55)) | Out-Null
            Start-Sleep -Milliseconds 400
            [FtNative]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
            [FtNative]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
            Start-Sleep -Milliseconds 800
        }
        $process.Refresh()
        $reconnectProof = Join-Path $env:USERPROFILE 'ft-reconnect.txt'
        Remove-Item $reconnectProof -ErrorAction SilentlyContinue
        Drop-SshConnections
        Save-Screen '50-own-terminal-stopped'
        Click-Terminal
        [System.Windows.Forms.SendKeys]::SendWait('r')
        Start-Sleep -Seconds 10
        Save-Screen '51-own-terminal-reconnected'
        [System.Windows.Forms.SendKeys]::SendWait('echo reconnect-ok>ft-reconnect.txt{ENTER}')
        Start-Sleep -Seconds 3
        if ((Test-Path $reconnectProof) -and ((Get-Content $reconnectProof -Raw) -match 'reconnect-ok')) { Log 'own terminal: R reconnected the dropped session' }
        else { Log 'own terminal: R did NOT reconnect the dropped session'; $failures++ }

        Drop-SshConnections
        Click-Terminal
        [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
        Start-Sleep -Seconds 3
        # Closing the tab leaves the home tab in front; the first PuTTY session is the tab next to it,
        # clicked by position because the tab strip has no names for automation.
        $main = $root.Current.BoundingRectangle
        [FtNative]::SetCursorPos([int]($main.X + 615), [int]($main.Y + 153)) | Out-Null
        Start-Sleep -Milliseconds 400
        [FtNative]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero)
        [FtNative]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
        Start-Sleep -Seconds 2
        Save-Screen '52-own-terminal-closed-putty-stopped'
        $stoppedText = 'Session stopped. Press R to reconnect or Enter to close the tab.'
        if (Click-Visible $stoppedText) {
            [System.Windows.Forms.SendKeys]::SendWait('r')
            Start-Sleep -Seconds 15
            $alertHandle = [FtNative]::FindWindow([NullString]::Value, 'PuTTY Security Alert')
            if ($alertHandle -ne [IntPtr]::Zero) { [FtNative]::SetForegroundWindow($alertHandle) | Out-Null; Start-Sleep -Milliseconds 500; [System.Windows.Forms.SendKeys]::SendWait('%a'); Start-Sleep -Seconds 5 }
            Save-Screen '53-putty-reconnected'
            $still = $false
            $condition = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $stoppedText)
            foreach ($element in $desktop.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)) {
                if (-not $element.Current.BoundingRectangle.IsEmpty -and -not $element.Current.IsOffscreen) { $still = $true }
            }
            if ($still) { Log 'PuTTY: the stopped strip is STILL there after R'; $failures++ } else { Log 'PuTTY: R reconnected the stopped session' }
        } else { Log 'PuTTY: the stopped strip did NOT appear'; $failures++ }
    }
} else { Log 'no test SSH server: end-to-end connection test skipped' }

foreach ($folder in @((Join-Path $env:APPDATA 'Freeterm'), $AppDir)) {
    Get-ChildItem -Path $folder -Filter '*.log' -ErrorAction SilentlyContinue | ForEach-Object {
        Copy-Item $_.FullName (Join-Path $OutDir ("app-" + $_.Name)) -Force
        Log "copied log $($_.FullName)"
    }
}

# No saved password may ever reach a log.
if ($env:FREETERM_PW_PASS) {
    foreach ($file in Get-ChildItem -Path $OutDir -File | Where-Object { $_.Extension -in '.log', '.json', '.txt' }) {
        if (Select-String -Path $file.FullName -SimpleMatch -Pattern $env:FREETERM_PW_PASS -Quiet) { Log "the test password was found in $($file.Name)"; $failures++ }
    }
    Log 'checked the logs for the test password'
}

Log "toolbar elements missing or unclickable: $failures"
$process.Refresh()
if ($process.HasExited) { Log "process died during the test, exit code $($process.ExitCode)"; exit 1 }
Stop-Process -Id $process.Id -Force
Log 'done'
if ($failures -gt 0) { exit 2 }
exit 0
