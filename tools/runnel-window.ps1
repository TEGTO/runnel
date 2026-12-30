# Runs Runnel on its own settings and drives its window without the mouse and keyboard of the user: for the parity reviewer and for looking at changes.
#   . tools\runnel-window.ps1
#   $app = Start-Runnel artifacts\publish\Runnel.exe artifacts\parity\runnel-home C:\some\test\repository
#   Send-RunnelClick $app 100 50             # in units of 96 dpi, from the corner of the window's content; -Right for the other button
#   Send-RunnelKey $app 0x28                 # a virtual key; Send-RunnelText types into the text field that has the keyboard
#   Save-RunnelPicture $app picture.png
#   Stop-Runnel $app
# Shortcuts with Ctrl, Shift or Alt can't be sent this way, because Runnel asks Windows which keys are held down. Choose them from the menus.
# Neither can hovering be shown: Windows takes it back at once, because the real mouse is somewhere else.
Add-Type -ReferencedAssemblies System.Drawing @'
using System; using System.Drawing; using System.Runtime.InteropServices; using System.Text;
public static class RunnelWindow {
    [StructLayout(LayoutKind.Sequential)] public struct Box { public int Left, Top, Right, Bottom; }
    delegate bool Visit(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(Visit visit, IntPtr data);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder name, int size);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window, out Box box);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Box box);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    public static void SeePixels() { SetThreadDpiAwarenessContext(new IntPtr(-4)); }
    static string ClassOf(IntPtr window) { var name = new StringBuilder(64); GetClassName(window, name, 64); return name.ToString(); }
    // "#32768" is an open context menu, "Runnel.Main" the window.
    public static IntPtr Find(uint process, string kind) {
        var found = IntPtr.Zero;
        EnumWindows((w, d) => { uint p; GetWindowThreadProcessId(w, out p); if (p == process && ClassOf(w) == kind) found = w; return found == IntPtr.Zero; }, IntPtr.Zero);
        return found;
    }
    [StructLayout(LayoutKind.Sequential)] struct Input { public int Size, Flags; public IntPtr Active, Focus, Capture, Menu, Move, Caret; public Box At; }
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref Input info);
    // What would get the keys, also while another program is in front.
    public static IntPtr Focused(IntPtr window) {
        uint process; var info = new Input { Size = Marshal.SizeOf(typeof(Input)) };
        return GetGUIThreadInfo(GetWindowThreadProcessId(window, out process), ref info) && info.Focus != IntPtr.Zero ? info.Focus : window;
    }
    public static void Resize(IntPtr window, int width, int height) {
        Box outer, inner; GetWindowRect(window, out outer); GetClientRect(window, out inner);
        SetWindowPos(window, IntPtr.Zero, 0, 0, width + outer.Right - outer.Left - inner.Right, height + outer.Bottom - outer.Top - inner.Bottom, 0x16);
    }
    public static void Save(IntPtr window, string path) {
        Box box; GetClientRect(window, out box);
        using (var picture = new Bitmap(Math.Max(1, box.Right), Math.Max(1, box.Bottom))) {
            using (var graphics = Graphics.FromImage(picture)) { var dc = graphics.GetHdc(); PrintWindow(window, dc, 3); graphics.ReleaseHdc(dc); }
            picture.Save(path);
        }
    }
}
'@

function Start-Runnel([string]$Exe, [string]$HomeFolder, [string]$Repository, [int]$Width = 1200, [int]$Height = 760) {
    New-Item -ItemType Directory -Force $HomeFolder | Out-Null
    [RunnelWindow]::SeePixels()
    $before = $env:RUNNEL_HOME
    $env:RUNNEL_HOME = (Resolve-Path $HomeFolder).Path
    try {
        $arguments = @{}
        if ($Repository) { $arguments.ArgumentList = "`"$Repository`"" }
        $process = Start-Process $Exe -PassThru @arguments
    } finally { $env:RUNNEL_HOME = $before }
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        if ($process.HasExited -or $clock.Elapsed.TotalSeconds -gt 15) { throw 'Runnel did not open its window.' }
        Start-Sleep -Milliseconds 50
        $window = [RunnelWindow]::Find($process.Id, 'Runnel.Main')
    } while ($window -eq [IntPtr]::Zero)
    $scale = [RunnelWindow]::GetDpiForWindow($window) / 96
    # Twice: at first Windows may still count the title bar that Runnel takes away.
    foreach ($wait in 400, 400) {
        [RunnelWindow]::Resize($window, $Width * $scale, $Height * $scale)
        Start-Sleep -Milliseconds $wait
    }
    [pscustomobject]@{ Process = $process; Window = $window; Scale = $scale }
}

function Send-RunnelClick($App, [int]$X, [int]$Y, [switch]$Right) {
    $at = [IntPtr](([int]($Y * $App.Scale) -shl 16) -bor [int]($X * $App.Scale))
    $down, $up = if ($Right) { 0x204, 0x205 } else { 0x201, 0x202 }
    [void][RunnelWindow]::PostMessage($App.Window, $down, [IntPtr]1, $at)
    [void][RunnelWindow]::PostMessage($App.Window, $up, [IntPtr]0, $at)
    Start-Sleep -Milliseconds 300
}

# To the window or the text field, whichever has the keyboard. Click a field first.
function Send-RunnelKey($App, [int]$Key) {
    [void][RunnelWindow]::PostMessage([RunnelWindow]::Focused($App.Window), 0x100, [IntPtr]$Key, [IntPtr]0)
    Start-Sleep -Milliseconds 200
}

function Send-RunnelText($App, [string]$Text) {
    foreach ($letter in $Text.ToCharArray()) { [void][RunnelWindow]::PostMessage([RunnelWindow]::Focused($App.Window), 0x102, [IntPtr][int]$letter, [IntPtr]0) }
    Start-Sleep -Milliseconds 300
}

# Of an open context menu with -Menu.
function Save-RunnelPicture($App, [string]$Path, [switch]$Menu) {
    $window = if ($Menu) { [RunnelWindow]::Find($App.Process.Id, '#32768') } else { $App.Window }
    [RunnelWindow]::Save($window, $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path))
}

function Stop-Runnel($App) {
    [void][RunnelWindow]::PostMessage($App.Window, 0x10, [IntPtr]0, [IntPtr]0)
    if (-not $App.Process.WaitForExit(5000)) { $App.Process.Kill() }
}