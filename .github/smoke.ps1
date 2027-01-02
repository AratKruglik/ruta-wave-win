param([string]$Exe)
$ErrorActionPreference = 'Continue'
New-Item -ItemType Directory -Force smoke | Out-Null
Add-Type -AssemblyName System.Windows.Forms, System.Drawing, UIAutomationClient, UIAutomationTypes
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class W {
 [StructLayout(LayoutKind.Sequential)] public struct R { public int L,T,Rt,B; }
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
 [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x,int y,int w,int hh,uint f);
 [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
 [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
[DllImport("user32.dll")] public static extern void mouse_event(uint f,uint x,uint y,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string c,string t);
}
'@
[void][W]::SetProcessDPIAware()
try { Set-DisplayResolution -Width 1920 -Height 1080 -Force; Start-Sleep 2 } catch { "no Set-DisplayResolution" }
$b = [System.Windows.Forms.Screen]::PrimaryScreen; "screen $($b.Bounds) work $($b.WorkingArea)"
$script:n = 0; $script:shots = @()
function Shot($name) {
  $script:n++; $s = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $bmp = New-Object System.Drawing.Bitmap $s.Width, $s.Height; $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.CopyFromScreen(0,0,0,0,$bmp.Size); $r = New-Object W+R; [void][W]::GetWindowRect($script:h,[ref]$r)
  $x=[Math]::Max(0,$r.L); $y=[Math]::Max(0,$r.T); $cw=[Math]::Min($s.Width,$r.Rt)-$x; $ch=[Math]::Min($s.Height,$r.B)-$y
  $crop = $bmp.Clone((New-Object System.Drawing.Rectangle $x,$y,$cw,$ch), $bmp.PixelFormat)
  $ms = New-Object IO.MemoryStream; $crop.Save($ms, [System.Drawing.Imaging.ImageFormat]::Jpeg)
  $t = [Convert]::ToBase64String($ms.ToArray()); $script:shots += "IMG-BEGIN $('{0:d2}' -f $script:n)-$name"
  for ($k=0; $k -lt $t.Length; $k+=4000) { $script:shots += 'IMG ' + $t.Substring($k,[Math]::Min(4000,$t.Length-$k)) }
  $g.Dispose(); $bmp.Dispose(); $crop.Dispose()
}
function Rect { $r = New-Object W+R; [void][W]::GetWindowRect($script:h,[ref]$r); "x=$($r.L) y=$($r.T) w=$($r.Rt-$r.L) h=$($r.B-$r.T) zoomed=$([W]::IsZoomed($script:h))" }
$A = [System.Windows.Automation.AutomationElement]
function Root { $A::FromHandle($script:h) }
function Find($name, $type) {
  $c = New-Object System.Windows.Automation.PropertyCondition($A::NameProperty, $name)
  foreach ($e in (Root).FindAll('Descendants', $c)) { if (-not $type -or $e.Current.ControlType.ProgrammaticName -eq "ControlType.$type") { return $e } }
}
function Names { ((Root).FindAll('Descendants', [System.Windows.Automation.Condition]::TrueCondition) | % { $c=$_.Current; if ($c.Name) { "$($c.ControlType.ProgrammaticName -replace 'ControlType.','')[$($c.Name)]$(if(!$c.IsEnabled){'(off)'})$(if($c.IsOffscreen){'(hidden)'})" } }) -join ' | ' }
function Focused { $f=$A::FocusedElement.Current; "focus: $($f.ControlType.ProgrammaticName) [$($f.Name)] $($f.AutomationId)" }
function Press($name) { $e = Find $name 'Button'; if (!$e) { "!! no button $name"; return }; $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 900 }
function Click($name, $type) { $e = Find $name $type; if (!$e) { "!! nothing to click: $name"; return }; $r=$e.Current.BoundingRectangle; [void][W]::SetCursorPos([int]($r.X+$r.Width/2),[int]($r.Y+$r.Height/2)); [W]::mouse_event(2,0,0,0,[UIntPtr]::Zero); [W]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 900 }
function XButton($i) { $r = New-Object W+R; [void][W]::GetWindowRect($script:h,[ref]$r); [void][W]::SetCursorPos([int](($r.L+$r.Rt)/2)+100,[int](($r.T+$r.B)/2)+120); [W]::mouse_event(0x80,0,0,$i,[UIntPtr]::Zero); [W]::mouse_event(0x100,0,0,$i,[UIntPtr]::Zero); Start-Sleep -Milliseconds 900 }
function Headings { ((Root).FindAll('Descendants', (New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text))) | ? { !$_.Current.IsOffscreen } | % { $_.Current.Name }) -join ' | ' }
function Open {
  $script:p = Start-Process $Exe -ArgumentList "--component-gallery" -PassThru
  for ($i=0; $i -lt 60; $i++) { Start-Sleep -Milliseconds 500; $script:p.Refresh(); if ($script:p.HasExited) { break }; if ($script:p.MainWindowHandle -ne 0) { break } }
  Start-Sleep 6; $script:p.Refresh()
  if ($script:p.HasExited) { "!! exited with 0x$('{0:X8}' -f $script:p.ExitCode)"; Crash; exit 1 }
  $script:h = $script:p.MainWindowHandle; [void][W]::SetForegroundWindow($script:h); Start-Sleep 1
}
function Crash { Get-WinEvent -FilterHashtable @{LogName='Application'; Level=2} -MaxEvents 6 -ErrorAction SilentlyContinue | % { $_.Message } }
function CloseIt { [void]$script:p.CloseMainWindow(); if (!$script:p.WaitForExit(10000)) { "!! did not close" ; $script:p.Kill() } else { "closed, exit $($script:p.ExitCode)" } }
function Settings { Get-Content "$env:LOCALAPPDATA\RutaWave\settings.json" -Raw }

Get-Process | ? { $_.MainWindowHandle -ne 0 } | % { "window: $($_.Name) $($_.MainWindowTitle)" }
Stop-Process -Name WWAHost,UserOOBEBroker,CloudExperienceHostBroker -Force -ErrorAction SilentlyContinue; Start-Sleep 2

function MoveTo($x,$y) { [void][W]::SetCursorPos([int]$x,[int]$y); [W]::mouse_event(1,1,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 400 }
function Box($name,$type) { $e = Find $name $type; if ($e) { $e.Current.BoundingRectangle } else { Write-Host "!! no $name" } }
function Pos { $e = Find "Playback position" "Slider"; if (!$e) { return "!! no progress" }; $v=$e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current; $q=$e.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current; "position: [$($v.Value)] $([Math]::Round($q.Value,1)) of $([Math]::Round($q.Maximum,1)) step $($q.SmallChange) enabled=$($e.Current.IsEnabled)" }
function Status($name) { $e = Find $name; if ($e) { "$name status [$($e.Current.ItemStatus)] enabled=$($e.Current.IsEnabled)" } else { "!! no $name" } }
function Vol { $e = Find "Volume" "Slider"; if ($e) { "volume: $($e.GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value)" } else { "volume slider hidden" } }
function Size($bar) { [void][W]::SetWindowPos($script:h,[IntPtr]::Zero,20,20,$bar+32,760,4); Start-Sleep 1; MoveTo 5 5; $r = Box "Play" ; "asked bar $bar : $(Rect)" }
function Glide($x,$y) { $b=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds; $c=[System.Windows.Forms.Cursor]::Position; 1..10 | % { $px=$c.X+($x-$c.X)*$_/10; $py=$c.Y+($y-$c.Y)*$_/10; [W]::mouse_event(0x8001,[uint32][Math]::Round($px*65535/($b.Width-1)),[uint32][Math]::Round($py*65535/($b.Height-1)),0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 40 }; Start-Sleep -Milliseconds 900; "pointer $([System.Windows.Forms.Cursor]::Position)" }
function Mid($name,$type) { $r = Box $name $type; if ($r) { Glide ($r.X+$r.Width/2) ($r.Y+$r.Height/2) } }

Stop-Process -Name wsl -Force -ErrorAction SilentlyContinue
"== launch"; Open; $script:h=[W]::FindWindow([NullString]::Value,"Component gallery"); "gallery $h"; if ($h -eq 0) { exit 1 }
[void][W]::ShowWindow([W]::FindWindow([NullString]::Value,"RutaWave"),6)
[void][W]::SetWindowPos($h,[IntPtr]::Zero,10,10,1400,1020,4); [void][W]::SetForegroundWindow($h); Start-Sleep 3; Rect
function Log { $c = New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty,"GalleryLog"); "log: $((Root).FindFirst("Descendants",$c).Current.Name)" }
function Err($s) { $c = New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty,"GalleryError"); $e=(Root).FindFirst("Descendants",$c); if ($e) { "!! $s failed: $($e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value)" } else { "$s built" } }
function Wheel([int]$n) { [W]::mouse_event(0x0800,0,0,[BitConverter]::ToUInt32([BitConverter]::GetBytes([int]($n*120)),0),[UIntPtr]::Zero) }
function Tap { [W]::mouse_event(2,0,0,0,[UIntPtr]::Zero); [W]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 700 }
function Keys($k) { [System.Windows.Forms.SendKeys]::SendWait($k); Start-Sleep -Milliseconds 350 }
function Lines($re) { (Root).FindAll("Descendants",(New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty,[System.Windows.Automation.ControlType]::Button))) | % { $_.Current.Name } | ? { $_ -match $re } }
"== sections"; foreach ($s in "Cards","Shelves","States","Skeletons","2000 rows","home","explore","charts","artist","Rows") { Press $s; Start-Sleep 1; Err $s; $p.Refresh(); if ($p.HasExited) { "!! exited at $s"; Crash; exit 1 } }
"== rows"; Shot "rows"; (Lines "Track|Episode|Artist") | select -First 40
$rowName = "Track 1 With A Fairly Long Name, Test Artist, Test Album, 3:11"; $r = Box $rowName "Button"; "$r"; Glide ($r.X+$r.Width*0.6) ($r.Y+28); Shot "row-hover"; Tap; Log
Glide ($r.X+30) ($r.Y+28+56*3); Shot "thumb-hover"; Tap; Log
$e = Box "Test Artist" "Button"; Glide ($e.X+10) ($e.Y+6); Shot "link-hover"; Tap; Log
"== tab"; (Find "Skeletons" "Button").SetFocus(); 1..9 | % { Keys "{TAB}"; Focused }; Shot "row-focus"; Keys "{ENTER}"; Log; Keys "+{TAB}"; Keys "+{TAB}"; Focused; Keys "{ENTER}"; Log; (Find "Paused").GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle(); Start-Sleep 1; Shot "rows-paused"; (Find "Paused").GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
1..3 | % { Glide 700 600; Wheel -8; Start-Sleep 1; Shot "rows-down$_" }
"== cards"; Press "Cards"; Start-Sleep 3; Shot "cards"; $c = Box "Test Mix, Mix" "Button"; if ($c) { Glide ($c.X+90) ($c.Y+90); Shot "card-hover"; Glide ($c.X+28) ($c.Y+$c.Height-28); Tap; Log; Glide ($c.X+$c.Width-20) ($c.Y+20); Tap; Log }
"== shelves"; Press "Shelves"; Start-Sleep 2; $v = (Lines "^Test Video") | select -First 1; "card [$v]"; $c = Box $v "Button"; Glide ($c.X+90) ($c.Y+60); Wheel -2; Start-Sleep 1; $d = Box $v "Button"; "wheel over a carousel: $($c.Y) -> $($d.Y), x $($c.X) -> $($d.X)"; Shot "shelves-wheel"
[W]::keybd_event(0x10,0,0,[UIntPtr]::Zero); Wheel -2; Start-Sleep 1; [W]::keybd_event(0x10,0,2,[UIntPtr]::Zero); $d = Box $v "Button"; "shift wheel: y $($d.Y), x $($d.X)"; Shot "shelves-shift"
"== hosts"; (Get-Content tests/RutaWave.InnerTube.Tests/Fixtures/charts.json -Raw | Select-String '"url":\s*"(https[^"]+)' -AllMatches).Matches | select -First 3 | % { $u=$_.Groups[1].Value; try { "$((Invoke-WebRequest $u -UseBasicParsing).StatusCode)" } catch { "$($_.Exception.Message)" } }
1..4 | % { Glide 1000 500; Wheel -5; Start-Sleep 1; Shot "shelves-down$_" }
"== arrows"; Press "Shelves"; Start-Sleep 1; Glide 1352 293; Tap; Start-Sleep 1; Shot "arrow-right"; Tap; Glide 1304 293; Tap; Start-Sleep 1; Shot "arrow-left"
foreach ($s in "States","Skeletons","home","explore","charts","artist") { "== $s"; Press $s; Start-Sleep 4; Shot $s }
"== narrow"; Press "home"; [void][W]::SetWindowPos($h,[IntPtr]::Zero,10,10,760,900,4); Start-Sleep 2; Shot "home-narrow"; [void][W]::SetWindowPos($h,[IntPtr]::Zero,10,10,1400,1020,4); Start-Sleep 1
"== 2000"; Press "2000 rows"; Start-Sleep 2; Shot "long"; Log; Glide 700 600; $cpu=$p.TotalProcessorTime.TotalMilliseconds; $w=[Diagnostics.Stopwatch]::StartNew(); 1..60 | % { Wheel -5; Start-Sleep -Milliseconds 50 }; Start-Sleep 1; $p.Refresh(); "scroll: cpu $($p.TotalProcessorTime.TotalMilliseconds-$cpu) ms in $($w.ElapsedMilliseconds) ms, memory $([int]($p.WorkingSet64/1MB)) MB"; Log; Shot "long-down"
$p.Refresh(); "alive: $(!$p.HasExited)"; if ($p.HasExited) { Crash }
$script:shots
Stop-Process -Id $p.Id -Force
exit 0
