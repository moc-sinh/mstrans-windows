param([string]$Exe, [string]$DataDir, [string]$App = 'Zalo')
$ErrorActionPreference = 'Continue'
$sig = @"
using System; using System.Text; using System.Runtime.InteropServices;
public static class G {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, int dx, int dy, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
  public delegate bool CB(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] public static extern bool EnumWindows(CB cb, IntPtr l);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  public struct R { public int L, T, Rt, B; }
}
"@
Add-Type -TypeDefinition $sig
[G]::SetProcessDpiAwarenessContext([IntPtr](-4)) | Out-Null
Remove-Item -Recurse -Force $DataDir -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force -Path $DataDir | Out-Null
$env:MSTRANS_TEST_MODE = '1'; $env:MSTRANS_TEST_DATA_DIR = $DataDir
$p = Start-Process -FilePath $Exe -WorkingDirectory (Split-Path $Exe) -PassThru
Start-Sleep -Seconds 4
$t = Get-Process $App | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
$h = $t.MainWindowHandle
[G]::keybd_event(0x12,0,0,[UIntPtr]::Zero); [G]::keybd_event(0x12,0,2,[UIntPtr]::Zero); [G]::SetForegroundWindow($h) | Out-Null
Start-Sleep -Milliseconds 600
$r = New-Object G+R; [G]::GetWindowRect($h, [ref]$r) | Out-Null
$w = $r.Rt - $r.L; $ht = $r.B - $r.T

function ChipVisible() {
  $found = $null
  $cb = [G+CB]{ param($hh, $l)
    if ([G]::IsWindowVisible($hh)) { $pp = 0; [G]::GetWindowThreadProcessId($hh, [ref]$pp) | Out-Null
      if ($pp -eq $p.Id) { $sb = New-Object System.Text.StringBuilder 128; [G]::GetWindowText($hh, $sb, 128) | Out-Null
        if ($sb.ToString() -eq 'Dịch đoạn đã chọn') { $script:found = $hh } } }
    return $true }
  $script:found = $null
  [G]::EnumWindows($cb, [IntPtr]::Zero) | Out-Null
  return $script:found
}

# 1) drag inside the message area (60% x, 55% y), 160 px to the right
$x = $r.L + [int]($w * 0.60); $y = $r.T + [int]($ht * 0.55)
[G]::SetCursorPos($x, $y); Start-Sleep -Milliseconds 120
[G]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 120
for ($i = 1; $i -le 8; $i++) { [G]::SetCursorPos($x + 20 * $i, $y); Start-Sleep -Milliseconds 25 }
[G]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 400
$chip = ChipVisible
Write-Output ("drag in message area -> chip visible: " + [bool]$chip)
if ($chip) { $cr = New-Object G+R; [G]::GetWindowRect($chip, [ref]$cr) | Out-Null; Write-Output ("chip rect: {0},{1} {2}x{3}; drag end at {4},{5}" -f $cr.L, $cr.T, ($cr.Rt-$cr.L), ($cr.B-$cr.T), ($x+160), $y) }
Write-Output ("Zalo still foreground: " + ([G]::GetForegroundWindow() -eq $h))

# 2) plain click elsewhere hides the chip
[G]::SetCursorPos($r.L + [int]($w * 0.62), $r.T + [int]($ht * 0.45)); Start-Sleep -Milliseconds 100
[G]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80; [G]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 300
Write-Output ("after plain click -> chip visible: " + [bool](ChipVisible))

# 3) drag in the conversation list (10% x) must not show the chip
$x2 = $r.L + [int]($w * 0.10); $y2 = $r.T + [int]($ht * 0.50)
[G]::SetCursorPos($x2, $y2); Start-Sleep -Milliseconds 100
[G]::mouse_event(0x0002, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 80
[G]::SetCursorPos($x2 + 2, $y2 + 1); Start-Sleep -Milliseconds 40
[G]::mouse_event(0x0004, 0, 0, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 300
Write-Output ("tiny move in list -> chip visible: " + [bool](ChipVisible))

Stop-Process -Id $p.Id -Force
Start-Sleep -Milliseconds 300
Get-Content (Join-Path $DataDir 'Logs\*.log') | Where-Object { $_ -match 'selection|uia\.' }
