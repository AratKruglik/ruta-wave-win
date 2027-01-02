param([string]$Exe,[string]$Part)
# Temporary: drives the Debug player window of issue #15 through UI Automation (no mouse, so no user gesture in the page).
$ErrorActionPreference = 'Continue'
Add-Type -AssemblyName System.Windows.Forms, UIAutomationClient, UIAutomationTypes
Add-Type 'using System; using System.Runtime.InteropServices; public static class W { [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string c,string t); [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] public static extern bool LockWorkStation(); [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra); [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h,int c); [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x,int y,int w,int hh,uint f); }'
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

$script:seen = @{}
function NewLog { Texts $script:d | ? { $_ -match '^\d\d:\d\d:\d\d\.\d{3} ' -and !$script:seen[$_] } | % { $script:seen[$_] = 1; if ($_ -notmatch 'TimeChanged|QueueChanged|Shuffle|Repeat|Volume') { "    $($_.Substring(0,[Math]::Min(230,$_.Length)))" } } }
function Title { if ((State) -match '^Song: (.*?) ;') { $Matches[1] } }
# Plays for the given minutes, polling every 15 s: a poll with the same track and no later time is a stall.
function Hold($label,$minutes) {
  $c0 = @{}; Family | % { $c0[$_.ProcessId] = ($_.KernelModeTime+$_.UserModeTime)/1e7 }; $t0 = Get-Date; $e = Elapsed; $n = Title; $stalls = 0; $tracks = 0; $polls = 0
  while (((Get-Date)-$t0).TotalMinutes -lt $minutes) {
    Start-Sleep 15; $polls++; $e2 = Elapsed; $n2 = Title
    if ($n2 -ne $n) { $tracks++; "  $((Get-Date).ToString('HH:mm:ss')) next track: $n2 at $e2" } elseif ($e2 -le $e) { $stalls++; "  $((Get-Date).ToString('HH:mm:ss')) no progress: $(State)" }
    $e = $e2; $n = $n2; if ($polls % 4 -eq 0) { NewLog }
  }
  $sec = ((Get-Date)-$t0).TotalSeconds; $cpu = (Family | % { ($_.KernelModeTime+$_.UserModeTime)/1e7 - [double]$c0[$_.ProcessId] } | measure -Sum).Sum
  "RESULT $label : $([Math]::Round($sec/60,1)) min, polls $polls, without progress $stalls, track changes $tracks, cpu $([Math]::Round($cpu/$sec*100/$env:NUMBER_OF_PROCESSORS,2)) % of all cores ($([Math]::Round($cpu/$sec*100,1)) % of one)"
  Usage "RESULT $label memory"
  Family | % { $k = if ($_.CommandLine -match '--type=([\w-]+)') { $Matches[1] } else { 'main' }; "    $($_.Name) $k ws $([int]($_.WorkingSetSize/1MB)) private $([int]($_.PrivatePageCount/1MB)) cpu $([Math]::Round(($_.KernelModeTime+$_.UserModeTime)/1e7,1))" }
}
$id = 'dQw4w9WgXcQ'; Put $d "Video ID" $id
foreach ($step in 'load','load again','kill renderer','load after kill','kill renderer','kill renderer') {
  "== $step $((Get-Date).ToString('HH:mm:ss.fff'))"
  if ($step -like 'load*') { Press $d "Load" } else { Family | ? { $_.CommandLine -match '--type=renderer' } | % { Stop-Process -Id $_.ProcessId -Force } }
  for ($i=0; $i -lt 30; $i++) { Start-Sleep 1; if ((Elapsed) -gt 3) { break } }
  State; NewLog; if ((Elapsed) -gt 3) { $playing = 1; $try = $step; break }
}
if (!$playing) { "NOTHING PLAYS"; Stop-Process -Id $p.Id -Force; exit 0 }
"PLAYS after: $try"; if ($Part -eq "hidden") { Press $d "Repeat"; Start-Sleep 1; Press $d "Repeat"; Start-Sleep 1; State }
if ($Part -eq 'open') {
  Hold "window open" 30
  [void][W]::ShowWindow($h,6); Start-Sleep 1; Hold "window minimised" 10
  foreach ($k in 0x5B,0x11,0x44) { [W]::keybd_event($k,0,0,[UIntPtr]::Zero) }; foreach ($k in 0x44,0x11,0x5B) { [W]::keybd_event($k,0,2,[UIntPtr]::Zero) }; Start-Sleep 2
  "virtual desktops: $((Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops' -ErrorAction SilentlyContinue).VirtualDesktopIDs.Length/16)"
  Hold "other virtual desktop" 10
} else {
  Press $d "Hide main window"; Start-Sleep 1; "main window visible: $([W]::IsWindowVisible($h))"
  Hold "window hidden" 30
  foreach ($kind in 'renderer','browser') {
    while ((Elapsed) -lt 20) { Start-Sleep 2 }
    $b = Elapsed; "== kill $kind, before: $(State)"; $t0 = Get-Date
    Family | ? { $_.Name -eq 'msedgewebview2.exe' -and $(if ($kind -eq 'renderer') { $_.CommandLine -match '--type=renderer' } else { $_.CommandLine -notmatch '--type=' }) } | % { Stop-Process -Id $_.ProcessId -Force }
    Start-Sleep -Milliseconds 700; $e0 = -1
    for ($i=0; $i -lt 150; $i++) { Start-Sleep -Milliseconds 300; $e = Elapsed; if ($e0 -ge 0 -and $e -gt $e0) { break }; $e0 = $e }
    "RESULT kill $kind : position moves again $([Math]::Round(((Get-Date)-$t0).TotalSeconds,1)) s after the kill, before $b, now $(State)"; NewLog; Start-Sleep 40; "40 s later: $(State)"
  }
  "locked: $([W]::LockWorkStation())"; Start-Sleep 5; "LogonUI: $(@(Get-Process LogonUI -ErrorAction SilentlyContinue).Count)"
  Hold "workstation locked" 10
}
NewLog; Stop-Process -Id $p.Id -Force
exit 0
