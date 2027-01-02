param([string]$Exe,[string]$Part)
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
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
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
function FieldBox { $c = New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty,[System.Windows.Automation.ControlType]::Edit); (Root).FindAll("Descendants",$c) | ? { $_.Current.Name -eq "Search" } | select -First 1 }
function FieldText { $e = FieldBox; if ($e) { "field [$($e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value)] focus=$($e.Current.HasKeyboardFocus)" } else { "!! no field" } }
function ListRows { $f=(FieldBox).Current.BoundingRectangle; Buttons | ? { $_.BoundingRectangle.Y -gt $f.Bottom -and $_.BoundingRectangle.Y -lt 800 -and $_.BoundingRectangle.X -ge ($f.X-60) -and $_.BoundingRectangle.Width -gt 430 -and $_.BoundingRectangle.Width -lt 500 -and ($_.BoundingRectangle.Height -in 48,56) } }
function ListText { $l = ListRows; "list $(@($l).Count): $(($l | % { "$($_.Name)/$($_.BoundingRectangle.Height)" }) -join ' | ')" }
function ClickField { $r=(FieldBox).Current.BoundingRectangle; Glide ($r.X+60) ($r.Y+$r.Height/2); Tap }
function Chip($name) { $e = Buttons2 | ? { $_.Name -eq $name -and $_.BoundingRectangle.Height -eq 36 } | select -First 1; if (!$e) { "!! no chip $name"; return }; Glide ($e.BoundingRectangle.X+20) ($e.BoundingRectangle.Y+18); Tap }
function Buttons2 { (Root).FindAll("Descendants",[System.Windows.Automation.Condition]::TrueCondition) | ? { !$_.Current.IsOffscreen } | % { $_.Current } }
function Chord($vk) { [W]::keybd_event(0x11,0,0,[UIntPtr]::Zero); [W]::keybd_event($vk,0,0,[UIntPtr]::Zero); [W]::keybd_event($vk,0,2,[UIntPtr]::Zero); [W]::keybd_event(0x11,0,2,[UIntPtr]::Zero); Start-Sleep -Milliseconds 500 }

function Match($re) { Buttons2 | ? { $_.ControlType -eq $btn -and $_.Name -match $re } }
function AllBtn($re) { (Root).FindAll("Descendants",(New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty,$btn))) | ? { $_.Current.Name -match $re } }
function Go($re) { $e = AllBtn $re | select -First 1; if (!$e) { "!! no button like $re"; return }; "go [$($e.Current.Name)]"; $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke(); Start-Sleep -Milliseconds 700 }
function Rows { Buttons2 | ? { $_.ControlType -eq $btn -and $_.BoundingRectangle.Width -gt 400 -and $_.BoundingRectangle.Height -in 48,56,64 -and $_.BoundingRectangle.Y -gt 60 } }
function RowText { $r=@(Rows); "rows $($r.Count): $(($r | select -First 6 | % { "$($_.Name)/$($_.BoundingRectangle.Height)" }) -join ' | ')" }
function WaitRows($sec) { for ($i=0; $i -lt $sec*4; $i++) { if (@(Rows).Count -gt 0) { break }; Start-Sleep -Milliseconds 250 }; "rows after $($i/4) s" }
function Acts { "buttons: $((Buttons2 | ? { $_.ControlType -eq $btn -and $_.BoundingRectangle.Width -lt 400 -and $_.BoundingRectangle.Y -gt 60 } | select -First 24 | % { $q=$_.BoundingRectangle; "$($_.Name)@$([int]$q.X),$([int]$q.Y) $([int]$q.Width)x$([int]$q.Height)" }) -join ' | ')" }
function Query($q) { Chord 0x4C; Keys "^a"; Keys $q; Keys "{ENTER}"; Start-Sleep 5 }
function Wide($w) { [void][W]::SetWindowPos($script:h,[IntPtr]::Zero,10,10,$w,1020,4); Start-Sleep 1 }
function Flt { $c = New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty,[System.Windows.Automation.ControlType]::Edit); (Root).FindAll("Descendants",$c) | ? { $_.Current.Name -ne "Search" } | % { "filter [$($_.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value)] focus=$($_.Current.HasKeyboardFocus)" } }
function Hover($i) { $r=@(Rows)[$i].BoundingRectangle; Glide ($r.X+$r.Width*0.45) ($r.Y+6) }
function Headers { "headings: " + (((Root).FindAll("Descendants",[System.Windows.Automation.Condition]::TrueCondition) | ? { $_.GetCurrentPropertyValue($A::HeadingLevelProperty) -gt 80050 } | % { $_.Current.Name }) -join ' | ') }
"== launch"; $script:p = Start-Process $Exe -PassThru; for ($i=0; $i -lt 60; $i++) { Start-Sleep -Milliseconds 250; $p.Refresh(); if ($p.HasExited) { "!! exited"; Crash; exit 1 }; if ($p.MainWindowHandle -ne 0) { break } }
$script:h=$p.MainWindowHandle; Wide 1500; if (!(Find 'Player debug' 'Button')) { Press 'Toggle sidebar' }; [void][W]::SetForegroundWindow($h); Waits 30
function Mouse2($n) { $r = Box $n "Button"; Glide ($r.X+$r.Width/2) ($r.Y+$r.Height/2); Tap }

function Dbl { [W]::mouse_event(2,0,0,0,[UIntPtr]::Zero);[W]::mouse_event(4,0,0,0,[UIntPtr]::Zero);Start-Sleep -Milliseconds 120;[W]::mouse_event(2,0,0,0,[UIntPtr]::Zero);[W]::mouse_event(4,0,0,0,[UIntPtr]::Zero) }
function Texts { $A::FromHandle($script:d).FindAll('Descendants',(New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty,[System.Windows.Automation.ControlType]::Text))) | % { $_.Current.Name } }
function State { (Texts | ? { $_ -match '^Song:' } | select -First 1) -replace '\s*\r?\n\s*',' ; ' }
$script:seen=@{}
function NewLog { Texts | ? { $_ -match '^\d\d:\d\d:\d\d\.\d{3} ' -and !$script:seen[$_] } | % { $script:seen[$_] = 1; if ($_ -notmatch 'TimeChanged|QueueChanged|Volume') { "    $($_.Substring(0,[Math]::Min(260,$_.Length)))" } } }
function KillRenderer { Get-CimInstance Win32_Process | ? { $_.Name -eq 'msedgewebview2.exe' -and $_.CommandLine -match '--type=renderer' } | % { Stop-Process -Id $_.ProcessId -Force } }
function Head { (Buttons2 | ? { $_.Name -in "Play","Pause","Shuffle" } | % { "$($_.Name) [$($_.ItemStatus)] $([int]$_.BoundingRectangle.Y)" }) -join ' | ' }
if ($Part -eq 'play') {
  Press "Player debug"; Start-Sleep 2; $script:d=[W]::FindWindow([NullString]::Value,"Player debug"); [void][W]::SetWindowPos($d,[IntPtr]::Zero,1530,10,380,600,4); [void][W]::SetForegroundWindow($h); Start-Sleep 1
  Query "random access memories daft punk"; Go "^Random Access Memories, Album"; WaitRows 15; Start-Sleep 1; NewLog
  "== one click"; Hover 1; Tap; Start-Sleep 2; NewLog; State
  "== double click"; Hover 3; Dbl; Start-Sleep 4; NewLog; State; Shot "dbl"; Start-Sleep 8
  if (!(Find "Playback position" "Slider") -or (Pos) -match '\] 0 ') { "kill renderer"; KillRenderer; Start-Sleep 15 }; NewLog; State; Pos; RowText; Head; Shot "playing"
  "== header pause, play, shuffle"; $b=Buttons2 | ? { $_.Name -in "Play","Pause" -and $_.BoundingRectangle.Width -eq 64 } | select -First 1; "button [$($b.Name)]"; Glide ($b.BoundingRectangle.X+32) ($b.BoundingRectangle.Y+32); Tap; Start-Sleep 2; Head; Tap; Start-Sleep 2; Head; Mouse2 "Shuffle"; Start-Sleep 2; Head; NewLog; Shot "shuffled"
  "== enter on a row"; Hover 0; Tap; Keys "{DOWN}"; Focused; Keys "{ENTER}"; Start-Sleep 6; NewLog; State; RowText
  "== reveal"; Hover 2; Wheel -60; Start-Sleep 1; $c = AllBtn "Show current|Instant|Game of Love|Within|Giorgio" | select -Last 3 | % { $_.Current.Name }; "bar buttons $($c -join ' | ')"; Shot "bar"
  "== more with a queue"; Wheel 90; Start-Sleep 1; Mouse2 "More actions"; Start-Sleep 1; Shot "more"; Keys "{DOWN}"; Focused; Keys "{DOWN}"; Focused; Keys "{DOWN}"; Focused; Keys "{DOWN}"; Focused; Keys "{ENTER}"; Start-Sleep 1; Shot "dislike-guest"; Keys "{ESC}"
  "== alt click"; $b=Buttons2 | ? { $_.Name -in "Play","Pause" -and $_.BoundingRectangle.Width -eq 64 } | select -First 1; Glide ($b.BoundingRectangle.X+32) ($b.BoundingRectangle.Y+32); [W]::keybd_event(0x12,0,0,[UIntPtr]::Zero); Tap; [W]::keybd_event(0x12,0,2,[UIntPtr]::Zero); Start-Sleep 3; NewLog
} else {
  Query "daft punk"; Go "^Daft Punk, Artist|^Daft Punk$|^Daft Punk,"; Start-Sleep -Milliseconds 100; Shot "artist-loading"; WaitRows 12; RowText; Hover 2; Wheel -8; Start-Sleep 1; Shot "artist-mid"; Wheel -80; Start-Sleep 2; Shot "artist-about"; Go "^More$"; Shot "artist-about-open"
  "== playlist"; Query "top 500 songs of all time"; Chip "Community playlists"; Start-Sleep 4; Lines "views$" | select -First 5
  Go "^Top 500 Classic Rock songs,|^500 Greatest Love|^Top 500"; Start-Sleep -Milliseconds 100; Shot "playlist-loading"; WaitRows 15; Start-Sleep 1; RowText; Acts; Shot "playlist-wide"
  "== paging"; Hover 0; foreach ($k in 1..8) { Wheel -40; Start-Sleep -Milliseconds 900; "$(ScrollText) $(@(Rows)[0].Name)" }; Shot "playlist-down"
  $p.Refresh(); "mem $([int]($p.WorkingSet64/1MB)) MB"
  "== filter all"; Chord 0x46; Keys "love"; Flt; Shot "playlist-filter-loading"; foreach ($k in 1..5) { Start-Sleep 2; "$(ScrollText) rows $(@(Rows).Count)" }; Flt; RowText; Shot "playlist-filter"; Keys "{ESC}"; Start-Sleep 1; ScrollText; Hover 0; Wheel -900; Start-Sleep 3; Wheel -900; Start-Sleep 2; ScrollText; RowText; Shot "playlist-end"
  $p.Refresh(); "mem $([int]($p.WorkingSet64/1MB)) MB"
  "== narrow"; Wide 900; Start-Sleep 1; Wheel 900; Start-Sleep 1; Acts; Shot "playlist-narrow"
  "== back"; Press "Back"; Start-Sleep 1; Shot "back"
}
$p.Refresh(); "alive: $(!$p.HasExited) cpu $($p.TotalProcessorTime.TotalSeconds) mem $([int]($p.WorkingSet64/1MB)) MB"; if ($p.HasExited) { Crash }
$script:shots
Stop-Process -Id $p.Id -Force
exit 0
