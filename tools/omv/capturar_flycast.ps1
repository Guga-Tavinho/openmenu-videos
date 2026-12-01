param([string]$ProcName = "flycast", [string]$Out, [string]$Keys = "")
# Captures the Flycast window. Keys are posted straight to Flycast's own window
# (PostMessage), never sent as global keyboard input, so they cannot land in
# whatever other window has focus.
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class W {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
  [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint type);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
}
"@
$p = Get-Process $ProcName -ErrorAction Stop | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
$h = $p.MainWindowHandle
if ($Keys) {
  foreach ($k in $Keys.Split(",")) {
    if ($k -eq "wait") { Start-Sleep -Milliseconds 800; continue }
    $vk = switch ($k) { "down" {0x28} "up" {0x26} "left" {0x25} "right" {0x27} "enter" {0x0D} default {[int][char]$k.ToUpper()} }
    $ext = if ($vk -ge 0x25 -and $vk -le 0x28) { 1 } else { 0 }
    $sc = [W]::MapVirtualKey([uint32]$vk, 0)
    $down = [int64](1 -bor ($sc -shl 16) -bor ($ext -shl 24))
    $up = $down -bor 0xC0000000L
    [W]::PostMessage($h, 0x100, [IntPtr]$vk, [IntPtr]$down) | Out-Null   # WM_KEYDOWN
    Start-Sleep -Milliseconds 40
    [W]::PostMessage($h, 0x101, [IntPtr]$vk, [IntPtr]$up) | Out-Null     # WM_KEYUP
    Start-Sleep -Milliseconds 300
  }
}
$r = New-Object W+RECT
[W]::GetWindowRect($h, [ref]$r) | Out-Null
$w = $r.R - $r.L; $hh = $r.B - $r.T
$bmp = New-Object System.Drawing.Bitmap $w, $hh
$g = [System.Drawing.Graphics]::FromImage($bmp)
$dc = $g.GetHdc()
[W]::PrintWindow($h, $dc, 2) | Out-Null
$g.ReleaseHdc($dc)
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
"$w x $hh -> $Out"
