param([string]$Exe, [string]$DataDir, [int]$Seconds = 120, [string]$App = 'Zalo')
$ErrorActionPreference = 'Continue'
$sig = @"
using System; using System.Runtime.InteropServices;
public static class F {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
}
"@
Add-Type -TypeDefinition $sig
Remove-Item -Recurse -Force $DataDir -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $DataDir | Out-Null
$env:MSTRANS_TEST_MODE = '1'
$env:MSTRANS_TEST_DATA_DIR = $DataDir
$p = Start-Process -FilePath $Exe -WorkingDirectory (Split-Path $Exe) -PassThru
Start-Sleep -Seconds 4
$target = Get-Process $App -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
if (-not $target) { Write-Output "no $App window"; Stop-Process -Id $p.Id -Force; exit 1 }
$h = $target.MainWindowHandle
$previous = [F]::GetForegroundWindow()
# ALT tap releases the foreground lock so SetForegroundWindow succeeds.
[F]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero); [F]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero)
[F]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 500
Write-Output ("foreground is target: " + ([F]::GetForegroundWindow() -eq $h))
$cpu0 = (Get-Process -Id $p.Id).TotalProcessorTime
for ($s = 0; $s -lt $Seconds; $s += 5) {
  Start-Sleep -Seconds 5
  if ([F]::GetForegroundWindow() -ne $h) { [F]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero); [F]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero); [F]::SetForegroundWindow($h) | Out-Null; Write-Output 'refocused target' }
  if ($s -eq 40) { $cpuMid = (Get-Process -Id $p.Id).TotalProcessorTime; $tMid = Get-Date }
  $fg = [F]::GetForegroundWindow(); $fp = 0; [F]::GetWindowThreadProcessId($fg, [ref]$fp) | Out-Null
  $name = (Get-Process -Id $fp -ErrorAction SilentlyContinue).ProcessName
  Write-Output ("t+{0}s foreground={1} ({2})" -f ($s + 5), $name, $(if ($fg -eq $h) { 'target' } else { 'other' }))
}
$cpu1 = (Get-Process -Id $p.Id).TotalProcessorTime
Write-Output ("MSTrans CPU over {0}s: {1:N2}s ({2:N1}%)" -f $Seconds, ($cpu1 - $cpu0).TotalSeconds, (100 * ($cpu1 - $cpu0).TotalSeconds / $Seconds / [Environment]::ProcessorCount))
if ($cpuMid) { $span = ((Get-Date) - $tMid).TotalSeconds; Write-Output ("steady CPU over last {0:N0}s: {1:N2}s = {2:N0}% of one core" -f $span, ($cpu1 - $cpuMid).TotalSeconds, (100 * ($cpu1 - $cpuMid).TotalSeconds / $span)) }
Write-Output ("still foreground: " + ([F]::GetForegroundWindow() -eq $h))
Stop-Process -Id $p.Id -Force
# Hand the foreground back to whatever the user had before the test.
[F]::keybd_event(0x12, 0, 0, [UIntPtr]::Zero); [F]::keybd_event(0x12, 0, 2, [UIntPtr]::Zero); [F]::SetForegroundWindow($previous) | Out-Null
Start-Sleep -Milliseconds 500
Get-Content (Join-Path $DataDir 'Logs\*.log') | Where-Object { $_ -match 'context\.|uia\.|selection\.' }
