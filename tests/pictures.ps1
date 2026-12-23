# Starts the program in demo mode (no model is called) and saves pictures of its window.
param([string]$Exe, [string]$Out)
$ErrorActionPreference = 'Stop'
if (-not $env:CI) { throw 'This writes ForkCode settings and is meant for CI.' }
New-Item -ItemType Directory -Force $Out | Out-Null
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class W {
  [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int t, bool r);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
}
'@
function Stop-WithReason($name, $p) {
  Start-Sleep -Seconds 1
  Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = '.NET Runtime' } -MaxEvents 1 -ErrorAction SilentlyContinue | ForEach-Object { Write-Host $_.Message }
  throw "${name}: the program ended with code $($p.ExitCode)"
}
try { Set-DisplayResolution -Width 1920 -Height 1080 -Force | Out-Null } catch { "Resolution stays: $_" }
$screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
"Screen: $screen"
$w = [Math]::Min(1440, $screen.Width); $h = [Math]::Min(860, $screen.Height)
$dir = Join-Path $env:APPDATA 'ForkCode'
New-Item -ItemType Directory -Force $dir | Out-Null
$shots = @(
  @{ name = 'chat';      lang = 'en'; theme = 'dark';  args = @('--demo') },
  @{ name = 'sohbet';    lang = 'tr'; theme = 'dark';  args = @('--demo') },
  @{ name = 'light';     lang = 'en'; theme = 'light'; args = @('--demo') },
  @{ name = 'settings';  lang = 'en'; theme = 'dark';  args = @('--agentpage') },
  @{ name = 'providers'; lang = 'en'; theme = 'dark';  args = @('--providers') },
  @{ name = 'large';     lang = 'en'; theme = 'dark';  args = @('--demo'); scale = 1.5; size = @(1920, 1040) }
)
$wait = 15 # the first start also sets up WebView2
foreach ($s in $shots) {
  $scale = if ($s.scale) { $s.scale } else { 1.0 }
  $sw, $sh = if ($s.size) { [Math]::Min($s.size[0], $screen.Width), [Math]::Min($s.size[1], $screen.Height) } else { $w, $h }
  @{ UiScale = $scale; Language = $s.lang; Theme = $s.theme; SelectedModel = 'ollama:qwen3-coder' } | ConvertTo-Json | Set-Content (Join-Path $dir 'settings.json') -Encoding utf8
  $p = Start-Process (Resolve-Path $Exe) -ArgumentList (@("`"$PWD\src`"") + $s.args) -PassThru
  $end = (Get-Date).AddSeconds(40)
  while ($p.MainWindowHandle -eq 0) {
    if ($p.HasExited) { Stop-WithReason $s.name $p }
    if ((Get-Date) -gt $end) { throw "$($s.name): no window" }
    Start-Sleep -Milliseconds 300; $p.Refresh()
  }
  [W]::MoveWindow($p.MainWindowHandle, 0, 0, $sw, $sh, $true) | Out-Null
  [W]::SetForegroundWindow($p.MainWindowHandle) | Out-Null
  Start-Sleep -Seconds $wait; $wait = 7
  $bmp = New-Object System.Drawing.Bitmap $sw, $sh
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen(0, 0, 0, 0, $bmp.Size)
  $bmp.Save((Join-Path (Resolve-Path $Out) "$($s.name).png"))
  if ($p.HasExited) { Stop-WithReason $s.name $p }
  Stop-Process -Id $p.Id -Force
  "$($s.name): ok"
}
