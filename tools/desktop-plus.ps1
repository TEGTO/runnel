# Runs a copy of Desktop Plus on its own empty profile and drives its page: for comparing it with Runnel, by scripts and by the parity reviewer.
#   . tools\desktop-plus.ps1
#   $exe = Install-DesktopPlusCopy artifacts\clients\desktop-plus
#   $page = Start-DesktopPlusCopy $exe artifacts\parity\desktop-plus-data
#   Add-DesktopPlusRepository $page C:\some\test\repository
#   Invoke-DesktopPlusPage $page 'document.title'          # JavaScript; returns its value
#   Send-DesktopPlusClick $page '.toolbar-button button'   # a real click in the middle of the first match
#   Save-DesktopPlusPicture $page picture.png
#   Stop-DesktopPlusCopy $page
# Set GIT_CONFIG_GLOBAL to a file of your own first: Desktop Plus writes to it. Never point it at a repository of the user.

# A copy, because the installed one would register itself for links and could update itself.
# On an empty profile it imports the settings of its predecessors, and with them the repositories and the account of the user.
# Returns the exe, or nothing when Desktop Plus is not installed.
function Install-DesktopPlusCopy([string]$Folder, [string]$Installed = "$env:LOCALAPPDATA\DesktopPlus") {
    $newest = Get-ChildItem $Installed -Directory -Filter 'app-*' -ErrorAction SilentlyContinue | Sort-Object { [version]($_.Name -replace '[^0-9.]*([0-9.]+).*', '$1') } | Select-Object -Last 1
    if (-not $newest) { return }
    if (-not (Test-Path "$Folder\prepared")) {
        robocopy $newest.FullName $Folder /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw 'Desktop Plus was not copied.' }
        $app = (Resolve-Path "$Folder\resources\app").Path
        $bytes = [Text.Encoding]::GetEncoding(28591) # one letter per byte, so nothing else in the files changes
        $main = [IO.File]::ReadAllText("$app\main.js", $bytes)
        $quiet = [regex]::Replace($main, '[\w().]+\.app\.setAsDefaultProtocolClient\([^)]*\)', 'void 0')
        if ($quiet -eq $main) { throw 'This version of Desktop Plus registers itself in another way: look at its main.js first.' }
        $alone = $quiet.Replace('["GitHub Desktop Plus","GitHub Desktop"]', '[]')
        if ($alone -eq $quiet) { throw 'This version of Desktop Plus imports older settings in another way: look at its main.js first.' }
        [IO.File]::WriteAllText("$app\main.js", $alone, $bytes)
        $renderer = [IO.File]::ReadAllText("$app\renderer.js", $bytes)
        # Past the welcome screen, and without sending usage data.
        [IO.File]::WriteAllText("$app\renderer.js", "localStorage.setItem('has-shown-welcome-flow','1');localStorage.setItem('stats-opt-out','1');localStorage.setItem('has-sent-stats-opt-in-ping','1');`n$renderer", $bytes)
        Set-Content "$Folder\prepared" $newest.Name
    }
    (Resolve-Path "$Folder\DesktopPlus.exe").Path
}

function Start-DesktopPlusCopy([string]$Exe, [string]$Data) {
    if (-not $env:GIT_CONFIG_GLOBAL) { throw 'Set GIT_CONFIG_GLOBAL first, or Desktop Plus changes the configuration of the user.' }
    New-Item -ItemType Directory -Force $Data | Out-Null
    $Data = (Resolve-Path $Data).Path
    $isNew = -not (Test-Path "$Data\.config-migrated")
    Set-Content "$Data\.config-migrated" '' # with this file it skips the import
    Remove-Item "$Data\DevToolsActivePort" -ErrorAction SilentlyContinue
    $process = Start-Process $Exe -ArgumentList "`"--user-data-dir=$Data`" --remote-debugging-port=0" -PassThru
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $target = $null
    while (-not $target) {
        if ($clock.Elapsed.TotalSeconds -gt 30) { $process.Kill(); throw 'Desktop Plus did not start.' }
        Start-Sleep -Milliseconds 200
        $port = Get-Content "$Data\DevToolsActivePort" -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($port) { $target = Invoke-RestMethod "http://127.0.0.1:$port/json" | ForEach-Object { $_ } | Where-Object { $_.type -eq 'page' } | Select-Object -First 1 }
    }
    $socket = [Net.WebSockets.ClientWebSocket]::new()
    $socket.ConnectAsync($target.webSocketDebuggerUrl, [Threading.CancellationToken]::None).Wait()
    $page = [pscustomobject]@{ Process = $process; Socket = $socket; Id = 0 }
    Wait-DesktopPlusPage $page "!!document.querySelector('#desktop-app-contents')"
    if ($isNew) {
        $log = Get-Content (Get-ChildItem "$Data\logs" | Sort-Object LastWriteTime | Select-Object -Last 1).FullName
        if (-not ($log -match 'loading 0 repositories') -or ($log -match 'found account|Migrating')) { $process.Kill(); throw 'Desktop Plus did not start with an empty profile.' }
    }
    $page
}

function Send-DesktopPlusCommand($Page, [string]$Method, [hashtable]$Parameters = @{}) {
    $Page.Id++
    $message = [Text.Encoding]::UTF8.GetBytes((@{ id = $Page.Id; method = $Method; params = $Parameters } | ConvertTo-Json -Compress -Depth 8))
    $Page.Socket.SendAsync([ArraySegment[byte]]$message, 'Text', $true, [Threading.CancellationToken]::None).Wait()
    $buffer = [byte[]]::new(1MB)
    while ($true) {
        $all = [IO.MemoryStream]::new()
        do {
            $read = $Page.Socket.ReceiveAsync([ArraySegment[byte]]$buffer, [Threading.CancellationToken]::None).Result
            $all.Write($buffer, 0, $read.Count)
        } until ($read.EndOfMessage)
        $answer = [Text.Encoding]::UTF8.GetString($all.ToArray()) | ConvertFrom-Json
        if ($answer.id -eq $Page.Id) {
            if ($answer.error) { throw $answer.error.message }
            return $answer.result
        }
    }
}

function Invoke-DesktopPlusPage($Page, [string]$Script) {
    $result = Send-DesktopPlusCommand $Page 'Runtime.evaluate' @{ expression = $Script; returnByValue = $true; awaitPromise = $true }
    if ($result.exceptionDetails) { throw $result.exceptionDetails.exception.description }
    $result.result.value
}

function Wait-DesktopPlusPage($Page, [string]$Condition, [int]$Seconds = 15) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    while (-not (Invoke-DesktopPlusPage $Page $Condition)) {
        if ($clock.Elapsed.TotalSeconds -gt $Seconds) { throw "Not true within $Seconds s: $Condition" }
        Start-Sleep -Milliseconds 100
    }
}

# -Move only hovers.
function Send-DesktopPlusClick($Page, [string]$Selector, [string]$Button = 'left', [switch]$Move) {
    $at = Invoke-DesktopPlusPage $Page "(() => { const r = document.querySelector($($Selector | ConvertTo-Json)).getBoundingClientRect(); return { x: r.x + r.width / 2, y: r.y + r.height / 2 } })()"
    Send-DesktopPlusCommand $Page 'Input.dispatchMouseEvent' @{ type = 'mouseMoved'; x = $at.x; y = $at.y } | Out-Null
    if ($Move) { return }
    foreach ($type in 'mousePressed', 'mouseReleased') { Send-DesktopPlusCommand $Page 'Input.dispatchMouseEvent' @{ type = $type; x = $at.x; y = $at.y; button = $Button; clickCount = 1 } | Out-Null }
}

# At 100% unless told otherwise, so pictures and sizes are in the units of the style sheet.
function Set-DesktopPlusSize($Page, [int]$Width = 1200, [int]$Height = 760, [double]$Scale = 1) {
    Send-DesktopPlusCommand $Page 'Emulation.setDeviceMetricsOverride' @{ width = $Width; height = $Height; deviceScaleFactor = $Scale; mobile = $false } | Out-Null
}

function Save-DesktopPlusPicture($Page, [string]$Path) {
    $picture = Send-DesktopPlusCommand $Page 'Page.captureScreenshot' @{ format = 'png' }
    [IO.File]::WriteAllBytes($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path), [Convert]::FromBase64String($picture.data))
}

function Add-DesktopPlusRepository($Page, [string]$Path) {
    Invoke-DesktopPlusPage $Page "require('electron').ipcRenderer.emit('menu-event', {}, 'add-local-repository')" | Out-Null
    Wait-DesktopPlusPage $Page "!!document.querySelector('dialog#add-existing-repository input[type=text]')"
    $setPath = "(() => { const box = document.querySelector('dialog#add-existing-repository input[type=text]'); Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set.call(box, $($Path | ConvertTo-Json)); box.dispatchEvent(new Event('input', { bubbles: true })) })()"
    Invoke-DesktopPlusPage $Page $setPath | Out-Null
    Start-Sleep -Milliseconds 700 # it checks the folder first
    Invoke-DesktopPlusPage $Page "document.querySelector('dialog#add-existing-repository button[type=submit]').click()" | Out-Null
    Wait-DesktopPlusPage $Page "!document.querySelector('dialog#add-existing-repository')"
}

function Stop-DesktopPlusCopy($Page) {
    $Page.Process.CloseMainWindow() | Out-Null
    if (-not $Page.Process.WaitForExit(10000)) { $Page.Process.Kill() }
    $Page.Socket.Dispose()
}