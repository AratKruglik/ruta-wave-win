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
"== launch"; Open; Rect; Focused; Shot 'launch'; Names
"== tab"; 1..3 | % { [System.Windows.Forms.SendKeys]::SendWait('{TAB}'); Start-Sleep -Milliseconds 300; Focused }; Shot 'tab'
"== toggle"; Press 'Toggle sidebar'; Names; Shot 'sidebar-off'; Press 'Go'; Start-Sleep 1; Shot 'go-menu'; [System.Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 1; Press 'Toggle sidebar'
"== sections"; Click 'Explore' 'ListItem'; "explore: $(Headings)"; Click 'Library' 'ListItem'; "library: $(Headings)"; Shot 'library'
Press 'Back'; "back: $(Headings)"; Press 'Back'; "back: $(Headings)"; Press 'Forward'; "forward: $(Headings)"
XButton 1; "mouse back: $(Headings)"; XButton 2; "mouse forward: $(Headings)"
"== arrows"; Click 'Explore' 'ListItem'; [System.Windows.Forms.SendKeys]::SendWait('{DOWN}'); Start-Sleep 1; "down: $(Headings)"
"== resize"; [void][W]::SetWindowPos($h,[IntPtr]::Zero,40,30,900,700,4); Start-Sleep 1; Rect; Shot 'narrow'; "go visible: $((Find 'Go' 'Button') -ne $null)"
[void][W]::SetWindowPos($h,[IntPtr]::Zero,40,30,300,300,4); Start-Sleep 1; Rect; Shot 'minimum'
[void][W]::SetWindowPos($h,[IntPtr]::Zero,60,50,1200,760,4); Start-Sleep 1; Rect; "go visible: $((Find 'Go' 'Button') -ne $null)"
"== sign in"; Click 'Sign in' 'Button'; Start-Sleep 8; Shot 'sign-in'; Names; "all: $(($A::RootElement.FindAll('Descendants',(New-Object System.Windows.Automation.PropertyCondition($A::ProcessIdProperty,$p.Id))) | % { $_.Current.Name } | ? { $_ }) -join ' | ')"; [void][W]::SetWindowPos($h,[IntPtr]::Zero,40,30,720,600,4); Start-Sleep 2; Shot 'sign-in-min'; [System.Windows.Forms.SendKeys]::SendWait('{ESC}'); Start-Sleep 4; Shot 'after-cancel'; Names; [void][W]::SetWindowPos($h,[IntPtr]::Zero,60,50,1200,760,4); Start-Sleep 1
"== reopen"; CloseIt; Settings; Open; Rect; "page: $(Headings)"; Shot 'reopened'
"== maximised"; [void][W]::ShowWindow($h,3); Start-Sleep 2; Rect; Shot 'maximised'; CloseIt; Settings; Open; Rect; Shot 'reopened-maximised'
[void][W]::ShowWindow($h,9); Start-Sleep 2; Rect; CloseIt
"== broken settings"; Set-Content "$env:LOCALAPPDATA\RutaWave\settings.json" '{ broken'; Open; Rect; Get-ChildItem "$env:LOCALAPPDATA\RutaWave" | % Name; CloseIt
$script:shots
exit 0
