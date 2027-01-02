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
 [DllImport("user32.dll")] public static extern void mouse_event(uint f,uint x,uint y,uint d,UIntPtr e);
 [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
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
function PlayId($id) { $box = (Root).FindAll("Descendants",(New-Object System.Windows.Automation.PropertyCondition($A::ControlTypeProperty,[System.Windows.Automation.ControlType]::Edit))) | ? { $_.Current.Name -like "Video id*" } | select -First 1; if (!$box) { "!! no id box"; return }; $box.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($id); $box.SetFocus(); Start-Sleep -Milliseconds 300; [System.Windows.Forms.SendKeys]::SendWait("{ENTER}") }
Set-Service Audiosrv -StartupType Automatic; Start-Service Audiosrv; "audio: $((Get-Service Audiosrv).Status)"
"== launch"; Open; [void][W]::SetWindowPos($h,[IntPtr]::Zero,20,20,1432,760,4); Start-Sleep 12; if ((Find "Go" "Button") -ne $null) { Press "Toggle sidebar" }; Rect; Shot "launch"; "bar before a track: $((Find "Previous" "Button") -ne $null)"
"== start"; PlayId "dQw4w9WgXcQ"; Start-Sleep -Milliseconds 700; Names; Shot "starting"; 1..10 | % { Start-Sleep 3; Pos }; Shot "playing"; Names
Status "Playback time"; Status "Repeat"; Status "Mute"; Vol
"== widths"; foreach ($w in 1400,1100,900,720) { Size $w; Shot "bar-$w"; Vol }
$r = Box "Mute" "Button"; if ($r) { MoveTo ($r.X+10) ($r.Y+10); Start-Sleep 1; Shot "narrow-volume-hover"; Vol }
Press "More actions"; Shot "narrow-menu"; Names; [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep 1
Size 1400
"== progress"; $r = Box "Playback position" "Slider"; "$r"; MoveTo ($r.X+$r.Width*0.3) ($r.Y+3); Start-Sleep 1; Shot "hover"
[W]::mouse_event(2,0,0,0,[UIntPtr]::Zero); Start-Sleep -Milliseconds 200; MoveTo ($r.X+$r.Width*0.5) ($r.Y+3); Pos; Shot "drag"; [W]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep 3; "after a drag to the middle"; Pos
(Find "Playback position" "Slider").SetFocus(); [System.Windows.Forms.SendKeys]::SendWait("{RIGHT}"); Start-Sleep 1; "after Right"; Pos; Focused; Shot "progress-focus"
MoveTo ($r.X+$r.Width*0.9) ($r.Y+3); [W]::mouse_event(2,0,0,0,[UIntPtr]::Zero); [W]::mouse_event(4,0,0,0,[UIntPtr]::Zero); Start-Sleep 3; "after a click at 90 %"; Pos
"== space"; [System.Windows.Forms.SendKeys]::SendWait(" "); Start-Sleep 2; "play button: $((Find "Play" "Button") -ne $null)"; Pos; [System.Windows.Forms.SendKeys]::SendWait(" "); Start-Sleep 2; "pause button: $((Find "Pause" "Button") -ne $null)"
"== volume"; $r = Box "Mute" "Button"; MoveTo ($r.X+10) ($r.Y+10); 1..3 | % { [W]::mouse_event(0x800,0,0,[uint32]4294967176,[UIntPtr]::Zero); Start-Sleep -Milliseconds 300 }; Start-Sleep 1; Vol; Status "Mute"; Press "Mute"; Start-Sleep 1; Vol; Status "Unmute"; Shot "muted"; Press "Unmute"; Start-Sleep 1; Vol
"== modes"; $t = { param($n) $e = Find $n; if ($e) { $e.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle(); Start-Sleep 2; "$(Status $n) $($e.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)" } }
& $t "Repeat"; & $t "Repeat"; Shot "repeat-one"; & $t "Shuffle"; & $t "Up next"; & $t "Lyrics"; Shot "modes"; Press "Playback time"; Status "Playback time"
"== guest"; Click "Like" "Button"; Start-Sleep 1; Shot "like-guest"; [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep 1
"== next"; Press "Next"; Start-Sleep 6; Pos; Shot "next"; Press "Previous"; Start-Sleep 5; Pos
"== error"; PlayId "aaaaaaaaaaa"; 1..12 | % { Start-Sleep -Milliseconds 700; if ($_ -eq 5) { Shot "error" }; Headings }; Start-Sleep 18; Shot "error-later"; Headings
"== resume"; PlayId "dQw4w9WgXcQ"; Start-Sleep 20; CloseIt; Settings; Open; Start-Sleep 12; Rect; Pos; Shot "resumed"; Names; CloseIt
Crash
$script:shots
exit 0
