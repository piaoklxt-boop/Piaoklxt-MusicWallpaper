param([Parameter(Mandatory=$true)][string]$Renderer)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
$form = New-Object System.Windows.Forms.Form
$form.ShowInTaskbar = $false
$form.StartPosition = 'Manual'
$form.Location = New-Object System.Drawing.Point(-2000, 0)
$form.WindowState = 'Minimized'
$child = $null
try {
    $form.Show()
    [System.Windows.Forms.Application]::DoEvents()
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = (Resolve-Path -LiteralPath $Renderer).Path
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.EnvironmentVariables.Remove('QQMUSIC_WALLPAPER_TARGET_PROCESS')
    $info.EnvironmentVariables['QQMUSIC_WALLPAPER_TARGET_HWND'] = $form.Handle.ToInt64().ToString()
    $child = [Diagnostics.Process]::Start($info)
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while (!$child.HasExited -and $timer.Elapsed.TotalSeconds -lt 16) {
        [System.Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 50
    }
    if (!$child.HasExited) { throw 'Renderer did not exit for the minimized source.' }
    if ($child.ExitCode -ne 4) { throw "Expected first-frame timeout exit 4, got $($child.ExitCode)." }
    "PASS renderer exited cleanly after first-frame timeout (code 4)"
} finally {
    if ($child) {
        if (!$child.HasExited) { $child.Kill(); $child.WaitForExit() }
        $child.Dispose()
    }
    $form.Dispose()
}
