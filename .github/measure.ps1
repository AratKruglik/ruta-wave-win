param([string]$Exe)
# Temporary: drives the Debug player window of issue #15 through UI Automation (no mouse, so no user gesture in the page).
$ErrorActionPreference = 'Continue'
Add-Type -AssemblyName System.Windows.Forms, UIAutomationClient, UIAutomationTypes
Add-Type 'using System; using System.Runtime.InteropServices; public static class W { [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string c,string t); [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h,int c); [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x,int y,int w,int hh,uint f); }'
$A = [System.Windows.Automation.AutomationElement]; $T = [System.Windows.Automation.TreeScope]
function Find($h,$name,$type) { $c = New-Object System.Windows.Automation.PropertyCondition($A::NameProperty,$name); foreach ($e in $A::FromHandle($h).FindAll('Descendants',$c)) { if (!$type -or $e.Current.ControlType.ProgrammaticName -eq "ControlType.$type") { return $e } } }
function Press($h,$name) { $e = Find $h $name 'Button'; if (!$e) { "!! no button $name"; return }; $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Put($h,$name,$v) { $e = Find $h $name 'Edit'; if (!$e) { "!! no field $name"; return }; $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($v) }
function Texts($h) { $A::FromHandle($h).FindAll('Descendants',(New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text))) | % { $_.Current.Name } }
function State { (Texts $script:d | ? { $_ -match '^Song:' } | select -First 1) -replace '\s*\r?\n\s*',' ; ' }
function Elapsed { if ((State) -match 'Elapsed: ([\d.]+)') { [double]$Matches[1] } else { -1 } }
function Log($n) { Texts $script:d | ? { $_ -match '^\d\d:\d\d:\d\d\.\d{3} ' } | select -Last $n }
function Family { $all = Get-CimInstance Win32_Process; $ids = @($script:p.Id); do { $c = $ids.Count; $ids = @($all | ? { $ids -contains $_.ProcessId -or $ids -contains $_.ParentProcessId } | % { $_.ProcessId } | select -Unique) } while ($ids.Count -ne $c); $all | ? { $ids -contains $_.ProcessId } }
function Usage($label) { $f = Family; $ws = ($f | measure WorkingSetSize -Sum).Sum/1MB; $pr = ($f | measure PrivatePageCount -Sum).Sum/1MB; $cpu = ($f | % { ($_.KernelModeTime+$_.UserModeTime)/1e7 } | measure -Sum).Sum; $script:cpu=$cpu; "$label : $(@($f).Count) processes, working set $([int]$ws) MB, private $([int]$pr) MB, cpu total $([Math]::Round($cpu,1)) s" }
try { Set-DisplayResolution -Width 1920 -Height 1080 -Force; Start-Sleep 2 } catch { "no Set-DisplayResolution" }
"os $([Environment]::OSVersion.Version) arch $env:PROCESSOR_ARCHITECTURE cores $env:NUMBER_OF_PROCESSORS"
Get-CimInstance Win32_SoundDevice | % { "sound device: $($_.Name) $($_.Status)" }
Stop-Process -Name WWAHost,UserOOBEBroker,CloudExperienceHostBroker -Force -ErrorAction SilentlyContinue
$script:p = Start-Process $Exe -PassThru; for ($i=0; $i -lt 60; $i++) { Start-Sleep -Milliseconds 500; $p.Refresh(); if ($p.HasExited) { "!! exited"; exit 1 }; if ($p.MainWindowHandle -ne 0) { break } }
$script:h = $p.MainWindowHandle; [void][W]::SetWindowPos($h,[IntPtr]::Zero,10,10,1400,1000,4); Start-Sleep 8
if (!(Find $h "Player debug" "Button")) { "opening the sidebar"; Press $h "Toggle sidebar"; Start-Sleep 2 }; Press $h "Player debug"; Start-Sleep 3; $script:d = [W]::FindWindow([NullString]::Value,"Player debug"); "debug window $d"; if ($d -eq [IntPtr]::Zero) { Texts $h; exit 1 }
Usage "before load"
$playing = $null
Press $d "Hide main window"; Start-Sleep 1; "main window visible: $([W]::IsWindowVisible($h))"
$id = "dQw4w9WgXcQ"; Put $d "Video ID" $id; "sent $((Get-Date).ToString('HH:mm:ss.fff'))"; Press $d "Load"; $c0 = $null
for ($i=0; $i -lt 9; $i++) { Start-Sleep 10; "$(($i+1)*10) s: $(State)"; if ($i -eq 0) { Press $d "Next"; "Next pressed" } ; if ((Elapsed) -gt 2) { $playing = $id } }
Log 30
Usage "after load"
if ($playing) { "PLAYS $playing" } else { "NOTHING PLAYS" }
"== renderer killed"
$r = Family | ? { $_.Name -eq 'msedgewebview2.exe' -and $_.CommandLine -match '--type=renderer' }; "renderers: $(@($r).Count), before: $(State)"
$t0 = Get-Date; "killed $($t0.ToString('HH:mm:ss.fff'))"; $r | % { Stop-Process -Id $_.ProcessId -Force }
Start-Sleep 20; State; Log 12
Stop-Process -Id $p.Id -Force
exit 0
