param([string]$Exe)
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type 'using System; using System.Runtime.InteropServices; public static class W { [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x,int y,int w,int hh,uint f); }'
try { Set-DisplayResolution -Width 1920 -Height 1080 -Force | Out-Null; Start-Sleep 2 } catch { }
$k='HKLM:\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\RutaWave.exe'; New-Item $k -Force | Out-Null
New-Item C:\dumps -ItemType Directory -Force | Out-Null
Set-ItemProperty $k DumpFolder 'C:\dumps'; Set-ItemProperty $k DumpType 2 -Type DWord
$A=[System.Windows.Automation.AutomationElement]
"== launch"; $bad=0; $n=0; $end=(Get-Date).AddMinutes(5)
while ((Get-Date) -lt $end -and $bad -lt 2) {
  $n++; $uia = $n % 2; $p = Start-Process $Exe -PassThru; for ($i=0; $i -lt 60; $i++) { Start-Sleep -Milliseconds 250; $p.Refresh(); if ($p.HasExited -or $p.MainWindowHandle -ne 0) { break } }
  $t=Get-Date; [void][W]::SetWindowPos($p.MainWindowHandle,[IntPtr]::Zero,10,10,1500,1020,4)
  for ($i=0; $i -lt 16; $i++) { Start-Sleep -Milliseconds 400; if ($uia) { try { $c=$A::FromHandle($p.MainWindowHandle).FindAll('Descendants',[System.Windows.Automation.Condition]::TrueCondition).Count } catch {} }; $p.Refresh(); if ($p.HasExited) { break } }
  if ($p.HasExited) { $bad++; "launch $n uia=$uia died after $([int]((Get-Date)-$t).TotalMilliseconds) ms, code 0x$('{0:X8}' -f $p.ExitCode)" } else { Stop-Process -Id $p.Id -Force; Start-Sleep 1 }
}
"RESULT $bad of $n launches died"
$cdb=(Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\Debuggers\x64\cdb.exe' -ErrorAction SilentlyContinue).FullName; "cdb: $cdb"
$d=Get-ChildItem C:\dumps\*.dmp | select -First 1
if ($d -and $cdb) { & $cdb -z $d.FullName -y "srv*C:\sym*https://msdl.microsoft.com/download/symbols" -c ".ecxr; !analyze -v; q" | Select-Object -Last 260 }
exit 0
