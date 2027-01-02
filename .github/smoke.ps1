param([string]$Exe)
Add-Type 'using System; using System.Runtime.InteropServices; public static class W { [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x,int y,int w,int hh,uint f); }'
try { Set-DisplayResolution -Width 1920 -Height 1080 -Force; Start-Sleep 2 } catch { }
"== launch"; $bad=0
for ($n=1; $n -le 30; $n++) {
  $p = Start-Process $Exe -PassThru; for ($i=0; $i -lt 60; $i++) { Start-Sleep -Milliseconds 250; $p.Refresh(); if ($p.HasExited -or $p.MainWindowHandle -ne 0) { break } }
  [void][W]::SetWindowPos($p.MainWindowHandle,[IntPtr]::Zero,10,10,1500,1020,4)
  for ($i=0; $i -lt 16; $i++) { Start-Sleep -Milliseconds 500; if ($p.HasExited) { break } }
  if ($p.HasExited) { $bad++; "launch $n died after $($i/2) s, code 0x$('{0:X8}' -f $p.ExitCode)"; if (Test-Path "$env:TEMP\rw-crash.txt") { Get-Content "$env:TEMP\rw-crash.txt" -Raw; Remove-Item "$env:TEMP\rw-crash.txt" } } else { Stop-Process -Id $p.Id -Force; Start-Sleep 1 }
}
"RESULT $bad of 30 launches died"
exit 0
