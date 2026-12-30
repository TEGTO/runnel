# Opens the same repository in Runnel, SourceGit and Desktop Plus and measures each the same way. Child processes are counted.
#   Ready: from starting the exe until its window looks as it does in the end (99% of the picture).
#   Memory and CPU: once the client has settled. The first run of each client is a warm-up and not counted.
# Look at artifacts/clients/pictures afterwards: a client that showed a question instead of the repository was not measured.
# Prepare: publish.sh, and the portable SourceGit unpacked to artifacts/clients/sourcegit.
# Windows open on the real desktop, but may stay behind others. Clients already open are not touched or counted.
param(
    [string]$Repository,
    [int]$Runs = 5,
    [string]$DesktopPlus = "$env:LOCALAPPDATA\DesktopPlus"
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$clientsFolder = Join-Path $root 'artifacts\clients'
$pictures = Join-Path $clientsFolder 'pictures'
New-Item -ItemType Directory -Force $pictures, "$clientsFolder\sourcegit\data", "$clientsFolder\runnel-data" | Out-Null
if (-not $Repository) {
    $Repository = Join-Path $root 'artifacts\reference'
    dotnet run -c Release --project "$root\tests\Runnel.Perf.Tests" -- --make-repository $Repository
    if ($LASTEXITCODE) { throw 'The reference repository was not made.' }
}

# None of the clients may change the settings of the user.
$env:RUNNEL_HOME = "$clientsFolder\runnel-data"
$env:GIT_CONFIG_GLOBAL = "$clientsFolder\gitconfig"
Set-Content $env:GIT_CONFIG_GLOBAL "[user]`n`tname = Test`n`temail = test@example.com"
if (-not (Test-Path "$clientsFolder\sourcegit\data\preference.json")) { Set-Content "$clientsFolder\sourcegit\data\preference.json" '{"Check4UpdatesOnStartup":false}' }

# Desktop Plus is measured as a copy: the installed one would register itself for links and could update itself.
# On an empty profile it imports the settings of its predecessors, and with them the repositories and the account of the user.
$desktop = "$clientsFolder\desktop-plus"
$installed = Get-ChildItem $DesktopPlus -Directory -Filter 'app-*' -ErrorAction SilentlyContinue | Sort-Object { [version]($_.Name -replace '[^0-9.]*([0-9.]+).*', '$1') } | Select-Object -Last 1
if ($installed -and -not (Test-Path "$desktop\prepared")) {
    robocopy $installed.FullName $desktop /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw 'Desktop Plus was not copied.' }
    $bytes = [Text.Encoding]::GetEncoding(28591) # one letter per byte, so nothing else in the files changes
    $main = [IO.File]::ReadAllText("$desktop\resources\app\main.js", $bytes)
    $quiet = [regex]::Replace($main, '[\w().]+\.app\.setAsDefaultProtocolClient\([^)]*\)', 'void 0')
    if ($quiet -eq $main) { throw 'This version of Desktop Plus registers itself in another way: look at its main.js first.' }
    $alone = $quiet.Replace('["GitHub Desktop Plus","GitHub Desktop"]', '[]')
    if ($alone -eq $quiet) { throw 'This version of Desktop Plus imports older settings in another way: look at its main.js first.' }
    [IO.File]::WriteAllText("$desktop\resources\app\main.js", $alone, $bytes)
    $renderer = [IO.File]::ReadAllText("$desktop\resources\app\renderer.js", $bytes)
    # Past the welcome screen, and without sending usage data.
    [IO.File]::WriteAllText("$desktop\resources\app\renderer.js", "localStorage.setItem('has-shown-welcome-flow','1');localStorage.setItem('stats-opt-out','1');localStorage.setItem('has-sent-stats-opt-in-ping','1');`n$renderer", $bytes)
    Set-Content "$desktop\prepared" $installed.Name
}

$desktopData = "$clientsFolder\desktop-plus-data"
New-Item -ItemType Directory -Force $desktopData | Out-Null
Set-Content "$desktopData\.config-migrated" '' # the import again: with this file it is skipped

# Desktop Plus asks before it opens a repository for the first time. This answers in its page, through the port for developer tools.
function Add-ToDesktopPlus {
    $process = Start-Process "$desktop\DesktopPlus.exe" -ArgumentList "`"--user-data-dir=$desktopData`" --remote-debugging-port=0 `"--cli-open=$Repository`"" -PassThru
    try {
        Start-Sleep 8
        $log = Get-Content (Get-ChildItem "$desktopData\logs" | Sort-Object LastWriteTime | Select-Object -Last 1).FullName
        if (-not ($log -match 'loading 0 repositories') -or ($log -match 'found account|Migrating')) { throw 'Desktop Plus did not start with an empty profile.' }
        $port = (Get-Content "$desktopData\DevToolsActivePort")[0]
        $page = Invoke-RestMethod "http://127.0.0.1:$port/json" | ForEach-Object { $_ } | Where-Object type -eq 'page' | Select-Object -First 1
        $socket = [Net.WebSockets.ClientWebSocket]::new()
        $socket.ConnectAsync($page.webSocketDebuggerUrl, [Threading.CancellationToken]::None).Wait()
        $script = "document.querySelector('dialog#add-existing-repository button[type=submit]').click()"
        $message = [Text.Encoding]::UTF8.GetBytes((@{ id = 1; method = 'Runtime.evaluate'; params = @{ expression = $script } } | ConvertTo-Json -Compress))
        $socket.SendAsync([ArraySegment[byte]]$message, 'Text', $true, [Threading.CancellationToken]::None).Wait()
        $answer = [byte[]]::new(8192)
        $read = $socket.ReceiveAsync([ArraySegment[byte]]$answer, [Threading.CancellationToken]::None).Result
        $text = [Text.Encoding]::UTF8.GetString($answer, 0, $read.Count)
        if ($text -match 'exceptionDetails') { throw "Desktop Plus did not ask to add the repository: $text" }
        Start-Sleep 5
        $process.CloseMainWindow() | Out-Null
        if (-not $process.WaitForExit(10000)) { throw 'Desktop Plus did not close.' }
    }
    finally {
        if (-not $process.HasExited) { $process.Kill() }
    }
    Set-Content "$desktopData\added" $Repository
}

$clients = @(
    @{ Name = 'Runnel'; Exe = "$root\artifacts\publish\Runnel.exe"; Folder = "$root\artifacts\publish"; Arguments = '"{0}"' }
    @{ Name = 'SourceGit'; Exe = "$clientsFolder\sourcegit\SourceGit.exe"; Folder = "$clientsFolder\sourcegit"; Arguments = '"{0}"' }
    @{ Name = 'Desktop Plus'; Exe = "$desktop\DesktopPlus.exe"; Folder = $desktop; Arguments = "`"--user-data-dir=$desktopData`" `"--cli-open={0}`"" }
) | Where-Object { Test-Path $_.Exe }

Add-Type -ReferencedAssemblies System.Drawing @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

public static class ClientWindow
{
    const int Columns = 80, Rows = 60;
    const double SameShare = 0.99;

    delegate bool EnumProc(IntPtr window, IntPtr parameter);
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint milliseconds);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window, out int processId);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);

    public static void Prepare()
    {
        SetProcessDPIAware();
        timeBeginPeriod(1);
    }

    static IntPtr Find(int processId)
    {
        var found = IntPtr.Zero;
        EnumWindows((window, _) =>
        {
            int owner;
            Rect rect;
            GetWindowThreadProcessId(window, out owner);
            // Large enough to be the main window, not a splash screen or helper.
            if (owner == processId && IsWindowVisible(window) && GetWindowRect(window, out rect) && rect.Right - rect.Left > 400 && rect.Bottom - rect.Top > 400) found = window;
            return found == IntPtr.Zero;
        }, IntPtr.Zero);
        return found;
    }

    // Reads the window's own content, so it works while covered by others and never captures them.
    static Bitmap Capture(IntPtr window)
    {
        Rect rect;
        if (!GetWindowRect(window, out rect) || rect.Bottom <= rect.Top) return null;
        var content = new Bitmap(rect.Right - rect.Left, rect.Bottom - rect.Top, PixelFormat.Format32bppRgb);
        using (var graphics = Graphics.FromImage(content))
        {
            var dc = graphics.GetHdc();
            PrintWindow(window, dc, 2); // 2 = PW_RENDERFULLCONTENT: what the desktop shows, also for GPU-drawn windows
            graphics.ReleaseHdc(dc);
        }
        return content;
    }

    // The average colour of each part, because single pixels would mostly miss the text.
    static int[] Describe(Bitmap content)
    {
        var data = content.LockBits(new Rectangle(0, 0, content.Width, content.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        var line = new int[content.Width];
        var sums = new int[Columns * Rows];
        for (var y = 0; y < content.Height; y++)
        {
            Marshal.Copy(data.Scan0 + (y * data.Stride), line, 0, line.Length);
            for (var x = 0; x < line.Length; x++) sums[(y * Rows / content.Height * Columns) + (x * Columns / line.Length)] += (line[x] >> 8) & 0xFF;
        }
        content.UnlockBits(data);
        var pixels = content.Width * content.Height / (Columns * Rows);
        for (var i = 0; i < sums.Length; i++) sums[i] /= pixels;
        return sums;
    }

    static bool IsSame(int[] a, int[] b)
    {
        var same = 0;
        for (var i = 0; i < a.Length; i++) if (Math.Abs(a[i] - b[i]) <= 2) same++;
        return same >= a.Length * SameShare;
    }

    // Milliseconds from the start of the clock, or -1. Watches until nothing has changed for quietMs.
    public static double WaitUntilReady(int processId, Stopwatch clock, int quietMs, int timeoutMs, string picture)
    {
        var seen = new List<KeyValuePair<double, int[]>>();
        double changed = 0;
        while (clock.ElapsedMilliseconds < timeoutMs)
        {
            var at = clock.Elapsed.TotalMilliseconds;
            var window = Find(processId);
            using (var content = window == IntPtr.Zero ? null : Capture(window))
            {
                if (content != null)
                {
                    var parts = Describe(content);
                    if (seen.Count == 0 || !IsSame(parts, seen[seen.Count - 1].Value))
                    {
                        seen.Add(new KeyValuePair<double, int[]>(at, parts));
                        changed = at;
                    }
                    else if (at - changed > quietMs)
                    {
                        content.Save(picture, ImageFormat.Png);
                        return changed;
                    }
                }
            }
            Thread.Sleep(1);
        }
        return -1;
    }
}
'@
[ClientWindow]::Prepare()

# Windows reuses process ids, so a stale parent id can point at our process: anything older than the launch is not ours.
function Get-Tree([int]$Id, [datetime]$Launched) {
    $recent = Get-CimInstance Win32_Process -Property ProcessId, ParentProcessId, CreationDate | Where-Object { $_.CreationDate -ge $Launched }
    $ids = @($Id)
    for ($i = 0; $i -lt $ids.Count; $i++) { $ids += @($recent | Where-Object { $_.ParentProcessId -eq $ids[$i] } | ForEach-Object { [int]$_.ProcessId }) }
    Get-Process -Id $ids -ErrorAction SilentlyContinue | Where-Object { $_.StartTime -ge $Launched }
}

function Get-Median($Values) { ($Values | Sort-Object)[[int][Math]::Floor(@($Values).Count / 2)] }

function Measure-Client($Client) {
    $launched = Get-Date
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $process = Start-Process $Client.Exe -ArgumentList ($Client.Arguments -f $Repository) -PassThru
    try {
        $ready = [ClientWindow]::WaitUntilReady($process.Id, $clock, 1500, 30000, "$pictures\$($Client.Name).png")
        if ($ready -lt 0) { throw "$($Client.Name) was not ready within 30 s." }
        $tree = @(Get-Tree $process.Id $launched)
        if (-not $tree) { throw "$($Client.Name) handed the repository to a copy that was already running: close that one first." }
        $cpu = ($tree | Measure-Object CPU -Sum).Sum
        Start-Sleep 2
        $tree | ForEach-Object { $_.Refresh() }
        [pscustomobject]@{
            Ready = $ready
            Private = ($tree | Measure-Object PrivateMemorySize64 -Sum).Sum / 1MB
            WorkingSet = ($tree | Measure-Object WorkingSet64 -Sum).Sum / 1MB
            IdleCpu = (($tree | Measure-Object CPU -Sum).Sum - $cpu) * 1000 / 2
            Processes = $tree.Count
        }
    }
    finally {
        Get-Tree $process.Id $launched | Stop-Process -Force -ErrorAction SilentlyContinue
    }
}

if ((Test-Path "$desktop\prepared") -and (Get-Content "$desktopData\added" -ErrorAction SilentlyContinue) -ne $Repository) { Add-ToDesktopPlus }

$samples = @{}
$git = @()
# Clients take turns, so a slow moment of the machine doesn't hit only one of them.
foreach ($run in 0..$Runs) {
    $status = (Measure-Command { git -C $Repository --no-optional-locks status --porcelain=v2 --branch --untracked-files=all }).TotalMilliseconds
    if ($run -gt 0) { $git += $status }
    foreach ($client in $clients) {
        $sample = Measure-Client $client
        if ($run -gt 0) { $samples[$client.Name] += @($sample) }
    }
}

"git status: $([Math]::Round((Get-Median $git))) ms, $(git --version)"
$clients | ForEach-Object {
    $own = $samples[$_.Name]
    [pscustomobject]@{
        Client = $_.Name
        Version = (Get-Item $_.Exe).VersionInfo.ProductVersion -replace '\+.*'
        'Ready, ms' = [Math]::Round((Get-Median $own.Ready))
        'Range, ms' = '{0:F0}-{1:F0}' -f ($own.Ready | Measure-Object -Minimum).Minimum, ($own.Ready | Measure-Object -Maximum).Maximum
        'Private, MB' = [Math]::Round((Get-Median $own.Private), 1)
        'Working set, MB' = [Math]::Round((Get-Median $own.WorkingSet), 1)
        Processes = Get-Median $own.Processes
        'Idle CPU, ms/s' = [Math]::Round((Get-Median $own.IdleCpu), 1)
        'On disk, MB' = [Math]::Round((Get-ChildItem $_.Folder -Recurse -File | Where-Object Extension -ne '.pdb' | Measure-Object Length -Sum).Sum / 1MB, 1)
    }
} | Format-Table -AutoSize | Out-String -Width 220