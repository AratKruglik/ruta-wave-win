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
  $script:p = Start-Process $Exe -PassThru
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
function Wheel([int]$n) { [W]::mouse_event(0x0800,0,0,[BitConverter]::ToUInt32([BitConverter]::GetBytes([int]($n*120)),0),[UIntPtr]::Zero) }
function Tap { [W]::mouse_event(2,0,0,0,[UIntPtr]::Zero); [W]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 700 }
function Keys($k) { [System.Windows.Forms.SendKeys]::SendWait($k); Start-Sleep -Milliseconds 350 }
function Lines($re) { (Root).FindAll("Descendants",(New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty,[System.Windows.Automation.ControlType]::Button))) | % { $_.Current.Name } | ? { $_ -match $re } }
$btn=[System.Windows.Automation.ControlType]::Button
function Buttons { (Root).FindAll("Descendants",(New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty,$btn))) | ? { !$_.Current.IsOffscreen } | % { $_.Current } }
function Card($skip) { Buttons | ? { $_.BoundingRectangle.Width -gt 150 -and $_.BoundingRectangle.Width -eq $_.BoundingRectangle.Height -and $_.BoundingRectangle.X -gt 260 } | select -Skip $skip -First 1 }
function Waits($sec) { for ($i=0; $i -lt $sec*2; $i++) { if (Card 0) { break }; Start-Sleep -Milliseconds 500 }; "shown after $($i/2) s" }
function Section($name) { $c = New-Object System.Windows.Automation.PropertyCondition($A::NameProperty,$name); $e=(Root).FindAll("Descendants",$c) | ? { $_.Current.ControlType.ProgrammaticName -eq "ControlType.ListItem" } | select -First 1; $r=$e.Current.BoundingRectangle; Glide ($r.X+40) ($r.Y+$r.Height/2); Tap }
function ScrollText { $v=(Root).FindAll("Descendants",(New-Object System.Windows.Automation.PropertyCondition($A::IsScrollPatternAvailableProperty,$true))) | % { $q=$_.GetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern).Current; if ($q.VerticallyScrollable) { "[$([Math]::Round($q.VerticalScrollPercent,1))% view $([Math]::Round($q.VerticalViewSize,1))%]" } }; "scroll $v" }
"== launch"; $script:p = Start-Process $Exe -PassThru; for ($i=0; $i -lt 60; $i++) { Start-Sleep -Milliseconds 250; $p.Refresh(); if ($p.HasExited) { "!! exited"; Crash; exit 1 }; if ($p.MainWindowHandle -ne 0) { break } }
$script:h=$p.MainWindowHandle; [void][W]::SetWindowPos($h,[IntPtr]::Zero,10,10,1400,1020,4); [void][W]::SetForegroundWindow($h); Shot "first"; Waits 30; Start-Sleep 3; Shot "home"; Headings
$c = Card 0; "card [$($c.Name)] $($c.BoundingRectangle)"; ScrollText
"== paging"; 1..6 | % { Glide 900 600; Wheel -12; Start-Sleep 2; ScrollText }; Shot "home-end"; (Headings)
"== top"; Section "Home"; Start-Sleep 2; ScrollText
"== play a row or card"; $row = Buttons | ? { $_.AutomationId -eq "RowButton" } | select -First 1; if ($row) { "row [$($row.Name)]"; Glide ($row.BoundingRectangle.X+300) ($row.BoundingRectangle.Y+28); Tap; Shot "row-click"; Start-Sleep 8; Shot "row-playing" } else { "no rows on Home" }
$c = Card 0; Glide ($c.BoundingRectangle.X+90) ($c.BoundingRectangle.Y+90); Shot "card-hover"; Glide ($c.BoundingRectangle.X+28) ($c.BoundingRectangle.Y+$c.BoundingRectangle.Height-28); Tap; Shot "card-click"; Start-Sleep 9; Shot "card-playing"
"== open a card"; $c = Card 1; Glide ($c.BoundingRectangle.X+90) ($c.BoundingRectangle.Y+60); Tap; Start-Sleep 1; Shot "card-open"; (Headings); Press "Back"; Shot "back-at-once"; "back: $(if (Card 0) {'kept'} else {'reloading'})"; ScrollText
"== mood"; $chip = Buttons | ? { $_.BoundingRectangle.Height -eq 36 -and $_.BoundingRectangle.X -gt 260 -and $_.BoundingRectangle.Width -gt 50 } | select -Skip 1 -First 1; "chip [$($chip.Name)]"; Glide ($chip.BoundingRectangle.X+20) ($chip.BoundingRectangle.Y+18); Tap; Shot "mood-loading"; Waits 20; Start-Sleep 2; Shot "mood"; (Headings)
"== explore"; Section "Explore"; Shot "explore-loading"; Waits 20; Start-Sleep 3; Shot "explore"; (Headings)
foreach ($t in "New releases","Moods & genres","Charts") { "== $t"; $e = Buttons | ? { $_.Name -eq $t } | select -First 1; if (!$e) { "!! no tile"; continue }; Glide ($e.BoundingRectangle.X+100) ($e.BoundingRectangle.Y+40); Tap; Start-Sleep 6; Shot $t; (Headings); if ($t -eq "Moods & genres") { $m = Buttons | ? { $_.BoundingRectangle.Height -eq 64 -and $_.BoundingRectangle.X -gt 260 } | select -First 1; "category [$($m.Name)]"; Glide ($m.BoundingRectangle.X+80) ($m.BoundingRectangle.Y+30); Tap; Waits 15; Start-Sleep 2; Shot "category"; (Headings); Press "Back" }; if ($t -ne "Charts") { Press "Back" } }
"== country"; $cb=(Root).FindFirst("Descendants",(New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty,[System.Windows.Automation.ControlType]::ComboBox))); if ($cb) { "combo [$($cb.Current.Name)] at $($cb.Current.BoundingRectangle)"; $r=$cb.Current.BoundingRectangle; Glide ($r.X+40) ($r.Y+14); Tap; Shot "country-open"; Keys "{DOWN}"; Keys "{DOWN}"; Keys "{ENTER}"; Start-Sleep 5; Shot "country-picked"; (Headings); (Get-ChildItem "$env:LOCALAPPDATA" -Recurse -Filter settings.json -ErrorAction SilentlyContinue | ? { $_.FullName -match "Ruta" } | % { (Get-Content $_.FullName -Raw) -replace '(?s).*?("chartCountry"[^,}]*).*','$1' }) } else { "!! no country" }
"== show all"; Press "Back"; $e = Buttons | ? { $_.Name -eq "Show all" } | select -First 1; if ($e) { Glide ($e.BoundingRectangle.X+20) ($e.BoundingRectangle.Y+14); Tap; Waits 15; Start-Sleep 2; Shot "more"; (Headings); Press "Back" }
"== shift wheel"; Section "Home"; Start-Sleep 1; $c = Card 1; $x0=$c.BoundingRectangle.X; Glide ($x0+60) ($c.BoundingRectangle.Y+60); [W]::keybd_event(0x10,0,0,[UIntPtr]::Zero); Wheel -3; Start-Sleep 1; [W]::keybd_event(0x10,0,2,[UIntPtr]::Zero); Start-Sleep 1; Shot "shift-wheel"; "first card $x0 -> $((Card 0).BoundingRectangle.X) [$((Card 0).Name)]"; ScrollText
"== narrow"; [void][W]::SetWindowPos($h,[IntPtr]::Zero,10,10,900,800,4); Start-Sleep 2; Shot "narrow"
$p.Refresh(); "alive: $(!$p.HasExited) cpu $($p.TotalProcessorTime.TotalSeconds) mem $([int]($p.WorkingSet64/1MB)) MB"; if ($p.HasExited) { Crash }
$script:shots
Stop-Process -Id $p.Id -Force
exit 0
