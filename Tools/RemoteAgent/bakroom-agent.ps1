<#
.SYNOPSIS
BAKroom Remote Agent — полный Computer Use: экран, мышь, клавиатура, окна,
запуск программ, процессы, буфер обмена, видео-захват.

Работает на стандартных возможностях Windows 10/11 (PowerShell 5.1, .NET Framework,
Win32 API через Add-Type). Зависимостей и прав администратора не требует.

ЗАПУСК (PowerShell в папке проекта):
  powershell -ExecutionPolicy Bypass -File .\Tools\RemoteAgent\bakroom-agent.ps1 `
      -Relay "https://ПОРТ-ПЕСОЧНИЦА.e2b.app" `
      -Token "ТОКЕН" `
      -ProjectRoot "C:\путь\к\BAKroom"

Остановка: Ctrl+C. Лог: %TEMP%\bakroom-agent.log

Команды от агента:
  ping, info, screenshot, video, windows, focus, activate_desktop, launch,
  input (mouse_move / mouse_click / mouse_drag / key_press / key_type / scroll),
  exec, read, write, list, processes, kill, clipboard, notify
#>
param(
    [string]$Relay = '',
    [string]$Token = '',
    [Parameter(Mandatory = $true)][string]$ProjectRoot,
    [string]$AgentId = $env:COMPUTERNAME,
    [double]$PollSeconds = 1.0,
    [string]$ConfigFile = "C:\tools\bakroom-agent.config.json"
)

$ErrorActionPreference = 'Stop'
$script:Version = '2.0'
$script:ConfigFile = $ConfigFile
$script:LogPath = Join-Path $env:TEMP 'bakroom-agent.log'

function Get-Config {
    # Перечитываем конфиг с каждой попыткой подключения, чтобы можно было
    # обновить Relay/Token без перезапуска агента.
    $cfg = [ordered]@{}
    if (Test-Path -LiteralPath $script:ConfigFile) {
        try {
            $parsed = Get-Content -LiteralPath $script:ConfigFile -Raw -Encoding UTF8 | ConvertFrom-Json
            foreach ($prop in $parsed.PSObject.Properties) { $cfg[$prop.Name] = $prop.Value }
        } catch {
            Write-Log "Не удалось прочитать конфиг: $($_.Exception.Message)"
        }
    }
    if ($Relay)     { $cfg['Relay']     = $Relay }
    if ($Token)     { $cfg['Token']     = $Token }
    if ($ProjectRoot) { $cfg['ProjectRoot'] = $ProjectRoot }
    $script:Relay = [string]$cfg['Relay'].TrimEnd('/')
    $script:Token = [string]$cfg['Token']
    $script:Headers = @{ 'X-BAKroom-Token' = $script:Token }
    $script:Root = [IO.Path]::GetFullPath([string]$cfg['ProjectRoot']).TrimEnd('\')
    return $true
}

Get-Config

if (-not $script:Relay -or -not $script:Token) {
    throw "Не заданы Relay/Token. Создай $script:ConfigFile или передай через аргументы."
}

if (-not (Test-Path -LiteralPath $script:Root -PathType Container)) {
    throw "ProjectRoot не найден: $($script:Root)"
}

# --- Win32 P/Invoke ----------------------------------------------------------
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;

public static class Win32 {
    [DllImport("user32.dll", SetLastError = true)] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int X, int Y);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT lpPoint);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern IntPtr GetDesktopWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern uint GetWindowText(IntPtr hWnd, StringBuilder lpString, uint nMaxCount);
    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")]
    public static extern bool ReleaseCapture();

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X; public int Y; }
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    const uint INPUT_MOUSE = 0;
    const uint INPUT_KEYBOARD = 1;
    const uint KEYEVENTF_KEYUP = 0x02;
    const uint KEYEVENTF_UNICODE = 0x04;
    const uint KEYEVENTF_EXTENDEDKEY = 0x0100;

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT {
        public uint type;
        public MIAPI union;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct MIAPI {
        public MOUSEINPUT mi;
        public KEYBDINPUT ki;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct MOUSEINPUT {
        public int dx; public int dy; public uint mouseData;
        public uint dwFlags; public uint time; public IntPtr dwExtraInfo;
    }
    [StructLayout(LayoutKind.Sequential)]
    public struct KEYBDINPUT {
        public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo;
    }
    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    public static uint SendMouseEvent(uint flags, uint data, int dx, int dy) {
        INPUT[] inputs = new INPUT[1];
        inputs[0].type = INPUT_MOUSE;
        inputs[0].union.mi.dx = dx;
        inputs[0].union.mi.dy = dy;
        inputs[0].union.mi.mouseData = data;
        inputs[0].union.mi.dwFlags = flags;
        inputs[0].union.mi.dwExtraInfo = IntPtr.Zero;
        return SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
    }

    public static uint SendKeyEvent(ushort vk, uint flags) {
        INPUT[] inputs = new INPUT[1];
        inputs[0].type = INPUT_KEYBOARD;
        inputs[0].union.ki.wVk = vk;
        inputs[0].union.ki.wScan = 0;
        inputs[0].union.ki.dwFlags = flags;
        inputs[0].union.ki.dwExtraInfo = IntPtr.Zero;
        return SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
    }

    public static uint SendUnicodeText(string text) {
        uint total = 0;
        foreach (char ch in text) {
            INPUT[] down = new INPUT[1];
            down[0].type = INPUT_KEYBOARD;
            down[0].union.ki.wVk = 0;
            down[0].union.ki.wScan = (ushort)ch;
            down[0].union.ki.dwFlags = KEYEVENTF_UNICODE;
            INPUT[] up = new INPUT[1];
            up[0].type = INPUT_KEYBOARD;
            up[0].union.ki.wVk = 0;
            up[0].union.ki.wScan = (ushort)ch;
            up[0].union.ki.dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP;
            total += SendInput(1, down, Marshal.SizeOf(typeof(INPUT)));
            total += SendInput(1, up, Marshal.SizeOf(typeof(INPUT)));
        }
        return total;
    }

    public static string GetWindowTitle(IntPtr hWnd) {
        var sb = new StringBuilder(256);
        GetWindowText(hWnd, sb, 256);
        return sb.ToString();
    }
}
'@

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

# --- утилиты ---------------------------------------------------------------
function Write-Log([string]$Message) {
    $line = ('[{0}] {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Message)
    Write-Host $line
    try { Add-Content -LiteralPath $script:LogPath -Value $line -Encoding UTF8 } catch { }
}

function Invoke-RelayGet([string]$Path) {
    return Invoke-RestMethod -Uri ($script:Relay + $Path) -Method Get -Headers $script:Headers -TimeoutSec 60
}

function Invoke-RelayPost([string]$Path, $BodyObject) {
    $json = ConvertTo-Json -InputObject $BodyObject -Depth 10 -Compress
    return Invoke-RestMethod -Uri ($script:Relay + $Path) -Method Post -Headers $script:Headers `
        -ContentType 'application/json; charset=utf-8' -Body $json -TimeoutSec 120
}

function Clamp-Int([int]$Value, [int]$Min, [int]$Max) {
    if ($Value -lt $Min) { return $Min }
    if ($Value -gt $Max) { return $Max }
    return $Value
}

function Resolve-SafePath([string]$Relative) {
    if ([string]::IsNullOrWhiteSpace($Relative)) { throw 'Пустой путь' }
    if ([IO.Path]::IsPathRooted($Relative)) {
        $full = [IO.Path]::GetFullPath($Relative)
    } else {
        $full = [IO.Path]::GetFullPath([IO.Path]::Combine($script:Root, $Relative))
    }
    $prefix = $script:Root + '\'
    if (-not $full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) -and
        -not $full.Equals($script:Root, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Путь вне папки проекта: $Relative"
    }
    return $full
}

function Capture-Rect($Rect) {
    $bmp = New-Object System.Drawing.Bitmap($Rect.Width, $Rect.Height)
    $gfx = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $gfx.CopyFromScreen($Rect.Location, [System.Drawing.Point]::Empty, $Rect.Size)
        return $bmp
    } finally {
        $gfx.Dispose()
    }
}

function Encode-Bitmap($Bmp) {
    $ms = New-Object System.IO.MemoryStream
    try {
        $Bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        return [Convert]::ToBase64String($ms.ToArray())
    } finally {
        $ms.Dispose()
        $Bmp.Dispose()
    }
}

function Get-WindowInfo([IntPtr]$HWnd) {
    $title = [Win32]::GetWindowTitle($HWnd)
    $winPid = 0
    [void][Win32]::GetWindowThreadProcessId($HWnd, [ref]$winPid)
    $proc = $null
    try { $proc = Get-Process -Id $winPid -ErrorAction Stop } catch { }
    $rect = New-Object Win32+RECT
    $visible = [Win32]::IsWindowVisible($HWnd)
    $info = [ordered]@{
        hwnd = [int]$HWnd
        title = $title
        process = if ($proc) { $proc.ProcessName } else { '?' }
        pid = $winPid
        visible = $visible
    }
    if ([Win32]::GetWindowRect($HWnd, [ref]$rect)) {
        $info.left = $rect.Left
        $info.top = $rect.Top
        $info.right = $rect.Right
        $info.bottom = $rect.Bottom
        $info.width = [math]::Max(0, $rect.Right - $rect.Left)
        $info.height = [math]::Max(0, $rect.Bottom - $rect.Top)
    }
    return $info
}

function Find-Windows([string]$Match) {
    $result = New-Object System.Collections.ArrayList
    $callback = {
        param($hWnd, $lp)
        if ([Win32]::IsWindowVisible($hWnd)) {
            $info = Get-WindowInfo $hWnd
            if ($info.title) {
                if (-not $Match) {
                    [void]$result.Add($info)
                } else {
                    if ($info.title -match $Match -or $info.process -match $Match) {
                        [void]$result.Add($info)
                    }
                }
            }
        }
        return $true
    }
    [Win32]::EnumWindows([Win32+EnumWindowsProc]$callback, [IntPtr]::Zero) | Out-Null
    return @($result)
}

function Focus-Window([string]$Match) {
    $wins = @(Find-Windows $Match)
    if (-not $wins) { throw "Окно не найдено: $Match" }
    $win = $wins | Sort-Object { $_.height * $_.width } -Descending | Select-Object -First 1
    $fg = [Win32]::GetForegroundWindow()
    $fgThread = 0
    $fgPid = 0
    if ($fg -ne [IntPtr]::Zero) {
        $fgThread = [Win32]::GetWindowThreadProcessId($fg, [ref]$fgPid)
    }
    $winPid = 0
    $targetThread = [Win32]::GetWindowThreadProcessId([IntPtr]$win.hwnd, [ref]$winPid)
    if ($targetThread -ne 0 -and $fgThread -ne 0 -and $targetThread -ne $fgThread) {
        [Kernel32]::AttachThreadProcess([uint]$winPid, [uint]$fgThread) | Out-Null
    }
    [Win32]::ShowWindow([IntPtr]$win.hwnd, 9) | Out-Null
    Start-Sleep -Milliseconds 100
    [Win32]::SetForegroundWindow([IntPtr]$win.hwnd) | Out-Null
    return $win
}

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class Kernel32 {
    [DllImport("kernel32.dll", SetLastError = true)]
    public static extern uint AttachThreadProcess(uint dwProcessId, uint dwThreadId);
}
'@

function Activate-DesktopWindow([string]$Match) {
    # Скрыть все окна (активный рабочий стол), затем фокус на заданном окне
    $all = @(Find-Windows $null)
    $targetHwnd = 0
    if ($Match) {
        $win = Focus-Window $Match
        $targetHwnd = [int]$win.hwnd
    }
    foreach ($w in $all) {
        if ($w.title -and $w.hwnd -ne $targetHwnd) {
            try { [Win32]::ShowWindow([IntPtr]$w.hwnd, 6) | Out-Null } catch { }
        }
    }
    return [ordered]@{ ok = $true; minimized = $all.Count }
}

# --- ввод -------------------------------------------------------------------
function Get-CursorPos {
    $pt = New-Object Win32+POINT
    [Win32]::GetCursorPos([ref]$pt) | Out-Null
    return @($pt.X, $pt.Y)
}

function Move-MouseAbsolute([int]$X, [int]$Y, [int]$Steps = 1) {
    $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $nx = Clamp-Int ([int]$X) 0 $screen.Width
    $ny = Clamp-Int ([int]$Y) 0 $screen.Height
    $cur = Get-CursorPos
    $steps = [math]::Max(1, [int]$Steps)
    for ($i = 1; $i -le $steps; $i++) {
        [Win32]::SetCursorPos([int](($cur[0] + ($nx - $cur[0]) * $i / $steps)),
                              [int](($cur[1] + ($ny - $cur[1]) * $i / $steps))) | Out-Null
        Start-Sleep -Milliseconds 6
    }
    return $true
}

function Move-MouseRelative([int]$Dx, [int]$Dy, [int]$Steps = 1) {
    $cur = Get-CursorPos
    return Move-MouseAbsolute ($cur[0] + [int]$Dx) ($cur[1] + [int]$Dy) ([int]$Steps)
}

function Click-Mouse([string]$Button = 'left', [int]$Count = 1) {
    $down = 0; $up = 0
    switch ($Button.ToLowerInvariant()) {
        'left'   { $down = 0x02; $up = 0x04 }
        'right'  { $down = 0x08; $up = 0x10 }
        'middle' { $down = 0x20; $up = 0x40 }
        default  { throw "Неизвестная кнопка мыши: $Button" }
    }
    for ($i = 0; $i -lt [math]::Max(1, [int]$Count); $i++) {
        [Win32]::SendMouseEvent([uint]$down, 0, 0, 0) | Out-Null
        Start-Sleep -Milliseconds 50
        [Win32]::SendMouseEvent([uint]$up, 0, 0, 0) | Out-Null
        Start-Sleep -Milliseconds 50
    }
    return $true
}

function Drag-Mouse([int]$X, [int]$Y, [int]$DurationMs = 400) {
    $cur = Get-CursorPos
    [Win32]::SendMouseEvent(0x02, 0, 0, 0) | Out-Null
    [Win32]::ReleaseCapture() | Out-Null
    $startX = $cur[0]; $startY = $cur[1]
    $startTime = Get-Date
    $dur = Clamp-Int ([int]$DurationMs) 50 10000
    while (((Get-Date) - $startTime).TotalMilliseconds -lt $dur) {
        $t = ((Get-Date) - $startTime).TotalMilliseconds / $dur
        [Win32]::SetCursorPos([int](($startX + ($X - $startX) * $t)), [int](($startY + ($Y - $startY) * $t))) | Out-Null
        Start-Sleep -Milliseconds 20
    }
    [Win32]::SetCursorPos($X, $Y) | Out-Null
    [Win32]::SendMouseEvent(0x04, 0, 0, 0) | Out-Null
    return $true
}

function Scroll-Mouse([int]$Delta, [int]$X = -1, [int]$Y = -1) {
    if ($X -ge 0 -and $Y -ge 0) { [Win32]::SetCursorPos($X, $Y) | Out-Null }
    $data = [uint]([math]::Abs([int]$Delta) * 0xFFFF)
    [Win32]::SendMouseEvent(0x0800, $data, 0, 0) | Out-Null
    return $true
}

# --- клавиатура -------------------------------------------------------------
$script:VK = @{
    'enter'=0x0D; 'return'=0x0D; 'esc'=0x1B; 'escape'=0x1B; 'space'=0x20
    'backspace'=0x08; 'delete'=0x2E; 'del'=0x2E; 'insert'=0x2D
    'home'=0x24; 'end'=0x23; 'pageup'=0x21; 'pagedown'=0x22
    'up'=0x26; 'down'=0x28; 'left'=0x25; 'right'=0x27
    'ctrl'=0x11; 'control'=0x11; 'alt'=0x12; 'shift'=0x10; 'win'=0x5B
}
for ($i = 1; $i -le 12; $i++) { $script:VK['f' + $i] = 0x7B + ($i - 1) }

$script:VKExt = @{
    0x25=1; 0x26=1; 0x27=1; 0x28=1; 0x21=1; 0x22=1; 0x23=1; 0x24=1
    0x2D=1; 0x2E=1; 0x5B=1; 0x5C=1; 0x5D=1; 0x5E=1; 0x5F=1
}

function Get-VK([string]$Key) {
    $k = $Key.ToLowerInvariant()
    if ($script:VK.ContainsKey($k)) { return [int]$script:VK[$k] }
    if ($k.Length -eq 1) {
        $ch = [char]$k.ToUpperInvariant()
        if ($ch -ge 'A' -and $ch -le 'Z') { return [int][char]$ch }
        if ($ch -ge '0' -and $ch -le '9') { return [int][char]$ch }
        throw "Не удалось определить клавишу: $Key"
    }
    throw "Не удалось определить клавишу: $Key"
}

function Press-Key([string]$Key, [int]$Count = 1) {
    $vk = Get-VK $Key
    $ext = if ($script:VKExt.ContainsKey([int]$vk)) { 0x0100 } else { 0 }
    for ($i = 0; $i -lt [math]::Max(1, [int]$Count); $i++) {
        [Win32]::SendKeyEvent([ushort]$vk, [uint]$ext) | Out-Null
        Start-Sleep -Milliseconds 30
        [Win32]::SendKeyEvent([ushort]$vk, [uint]($ext -bor 0x02)) | Out-Null
        Start-Sleep -Milliseconds 30
    }
    return $true
}

function Type-Text([string]$Text) {
    [Win32]::SendUnicodeText([string]$Text) | Out-Null
    return $true
}

# --- запуск программ ---------------------------------------------------------
function Find-UnityEditor {
    $found = @()
    $roots = @(
        'C:\Program Files\Unity\Hub\Editor',
        (Join-Path $env:LOCALAPPDATA 'Unity\Hub\Editor'),
        'C:\Program Files\Unity\Editor'
    )
    foreach ($r in $roots) {
        if (Test-Path -LiteralPath $r) {
            $found += Get-ChildItem -LiteralPath $r -Filter 'Unity.exe' -Recurse -ErrorAction SilentlyContinue |
                ForEach-Object { $_.FullName }
        }
    }
    $cmd = Get-Command Unity.exe -ErrorAction SilentlyContinue
    if ($cmd) { $found += $cmd.Source }
    return @($found | Where-Object { $_ } | Select-Object -Unique)
}

function Get-SystemInfo {
    $os = Get-CimInstance Win32_OperatingSystem
    $cpu = Get-CimInstance Win32_Processor | Select-Object -First 1
    $gpus = @(Get-CimInstance Win32_VideoController | ForEach-Object {
        [ordered]@{
            name = $_.Name
            driver = $_.DriverVersion
            vram_mb = if ($_.AdapterRAM) { [math]::Round($_.AdapterRAM / 1MB) } else { $null }
        }
    })
    return [ordered]@{
        agent_version = $script:Version
        computer = $env:COMPUTERNAME
        user = $env:USERNAME
        os = "$($os.Caption) ($($os.Version))"
        cpu = if ($cpu) { $cpu.Name } else { 'unknown' }
        cores = if ($cpu) { $cpu.NumberOfCores } else { $null }
        ram_gb = [math]::Round($os.TotalVisibleMemorySize / 1MB, 1)
        free_ram_gb = [math]::Round($os.FreePhysicalMemory / 1MB, 1)
        gpus = $gpus
        unity_editors = @(Find-UnityEditor)
        project_root = $script:Root
        display = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds.ToString()
    }
}

function Launch-Program([string]$Program, [string]$Arguments = '', [string]$WorkingDir = '') {
    if (-not $Program) { throw 'Не задан Program' }
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $Program
    if ($Arguments) { $psi.Arguments = $Arguments }
    if ($WorkingDir -and (Test-Path -LiteralPath $WorkingDir)) { $psi.WorkingDirectory = $WorkingDir }
    $psi.UseShellExecute = $true
    $proc = [System.Diagnostics.Process]::Start($psi)
    return [ordered]@{ ok = $true; pid = $proc.Id; program = $Program; arguments = $Arguments }
}

function Kill-Process([string]$Target) {
    if (-not $Target) { throw 'Не задан Target' }
    $tmp = 0
    $procs = @(Get-Process -ErrorAction SilentlyContinue | Where-Object {
        $_.ProcessName -eq $Target -or
        ([int]::TryParse($Target, [Globalization.NumberStyles]::Integer, [Globalization.CultureInfo]::InvariantCulture, [ref]$tmp) -and $_.Id -eq $tmp)
    })
    if (-not $procs) { return @{ ok = $false; error = "Процесс не найден: $Target" } }
    $killed = @()
    foreach ($p in $procs) {
        try { Stop-Process -Id $p.Id -Force -ErrorAction Stop | Out-Null; $killed += ($p.ProcessName + ':' + $p.Id) } catch { }
    }
    return [ordered]@{ ok = ($killed.Count -gt 0); killed = $killed }
}

function Get-ProcessList {
    $items = @(Get-Process | Sort-Object WorkingSet64 -Descending | Select-Object -First 60 | ForEach-Object {
        [ordered]@{
            name = $_.ProcessName
            pid = $_.Id
            cpu = if ($_.CPU) { [math]::Round($_.CPU, 1) } else { $null }
            mem_mb = [math]::Round($_.WorkingSet64 / 1MB, 1)
            window = $(if ($_.MainWindowTitle) { $_.MainWindowTitle } else { '' })
        }
    })
    return [ordered]@{ ok = $true; processes = $items; count = $items.Count }
}

# --- файлы ------------------------------------------------------------------
function Write-FileText([string]$Path, [string]$Content) {
    $full = Resolve-SafePath $Path
    $dir = [IO.Path]::GetDirectoryName($full)
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    [IO.File]::WriteAllText($full, $Content, (New-Object System.Text.UTF8Encoding($false)))
    return [ordered]@{ ok = $true; path = $full; bytes = (Get-Item -LiteralPath $full).Length }
}

function Read-FileText([string]$Path) {
    $full = Resolve-SafePath $Path
    if (-not (Test-Path -LiteralPath $full -PathType Leaf)) { throw "Файл не найден: $full" }
    $text = Get-Content -LiteralPath $full -Raw -Encoding UTF8
    return [ordered]@{ ok = $true; path = $full; length = $text.Length; content = $text }
}

function List-Directory([string]$Path) {
    $full = Resolve-SafePath $Path
    if (-not (Test-Path -LiteralPath $full)) { throw "Не найдено: $full" }
    $items = @(Get-ChildItem -LiteralPath $full -Force -ErrorAction SilentlyContinue | ForEach-Object {
        [ordered]@{
            name = $_.Name
            type = if ($_.PSIsContainer) { 'dir' } else { 'file' }
            bytes = if (-not $_.PSIsContainer) { $_.Length } else { $null }
        }
    })
    return [ordered]@{ ok = $true; path = $full; count = $items.Count; items = $items }
}

# --- запуск команд -----------------------------------------------------------
function Run-Exec([string]$CommandText, [int]$TimeoutSec) {
    if ([string]::IsNullOrWhiteSpace($CommandText)) { throw 'Пустая команда' }
    if ($CommandText -match '(?i)(Remove-Item\s+.*-Recurse|rmdir\s+/s|del\s+/f\s+/s|format\s+[a-z]:|diskpart|shutdown|Stop-Computer|Restart-Computer|reg\s+delete|Clear-Disk)') {
        throw 'Команда отклонена политикой безопасности агента'
    }
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = 'cmd.exe'
    $psi.Arguments = '/d /c ' + $CommandText
    $psi.WorkingDirectory = $script:Root
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $proc = New-Object System.Diagnostics.Process
    $proc.StartInfo = $psi
    $sbOut = New-Object System.Text.StringBuilder
    $sbErr = New-Object System.Text.StringBuilder
    $proc.add_OutputDataReceived({ param($s, $e) if ($e.Data -ne $null) { [void]$sbOut.AppendLine($e.Data) } })
    $proc.add_ErrorDataReceived({ param($s, $e) if ($e.Data -ne $null) { [void]$sbErr.AppendLine($e.Data) } })
    [void]$proc.Start()
    $proc.BeginOutputReadLine()
    $proc.BeginErrorReadLine()

    $timedOut = $false
    if (-not $proc.WaitForExit($TimeoutSec * 1000)) {
        $timedOut = $true
        try { & taskkill /T /F /PID $proc.Id 2>$null | Out-Null } catch { }
        [void]$proc.WaitForExit(3000)
    }
    $code = if ($proc.HasExited) { $proc.ExitCode } else { -1 }
    return [ordered]@{
        ok = (-not $timedOut -and $code -eq 0)
        timed_out = $timedOut
        exit_code = $code
        stdout = $sbOut.ToString().TrimEnd()
        stderr = $sbErr.ToString().TrimEnd()
    }
}

# --- видео-захват ------------------------------------------------------------
function Capture-Video([int]$Seconds, [int]$Fps, [int]$Width, [int]$Height) {
    $secs = Clamp-Int ([int]$Seconds) 1 60
    $fps = Clamp-Int ([int]$Fps) 2 60
    $w = Clamp-Int ([int]$Width) 160 3840
    $h = Clamp-Int ([int]$Height) 120 2160

    $screen = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $frameRect = $screen
    if ($screen.Width -gt $w -or $screen.Height -gt $h) {
        $scale = [math]::Min([double]$w / $screen.Width, [double]$h / $screen.Height)
        $frameRect = New-Object System.Drawing.Rectangle(0, 0, [int]($screen.Width * $scale), [int]($screen.Height * $scale))
    }

    $framesDir = Join-Path $env:TEMP ('bakroom-video-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $framesDir -Force | Out-Null
    $count = 0
    try {
        $start = Get-Date
        $interval = 1.0 / $fps
        while (((Get-Date) - $start).TotalSeconds -lt $secs) {
            $frame = Capture-Rect $frameRect
            $frame.Save((Join-Path $framesDir ('frame_{0:D6}.png' -f $count)), [System.Drawing.Imaging.ImageFormat]::Png)
            $frame.Dispose()
            $count++
            $sleep = $interval - ((Get-Date) - $start).TotalSeconds % $interval
            if ($sleep -gt 0.005) { Start-Sleep -Milliseconds ([int]($sleep * 1000)) }
        }
    } finally {
        $zipPath = Join-Path $env:TEMP ('bakroom-video-' + [guid]::NewGuid().ToString('N') + '.zip')
        try {
            if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
            [System.IO.Compression.ZipFile]::CreateFromDirectory($framesDir, $zipPath, [System.IO.Compression.CompressionLevel]::Fastest)
        } finally {
            try { Remove-Item -LiteralPath $framesDir -Recurse -Force } catch { }
        }
    }

    $bytes = [IO.File]::ReadAllBytes($zipPath)
    $base64 = [Convert]::ToBase64String($bytes)
    try { Remove-Item -LiteralPath $zipPath -Force } catch { }

    return [ordered]@{
        ok = $true
        frames = $count
        fps = $fps
        duration_sec = [math]::Round($secs, 1)
        width = $frameRect.Width
        height = $frameRect.Height
        zip_base64 = $base64
    }
}

# --- выполнение -------------------------------------------------------------
function Execute-Command($Command) {
    $type = [string]$Command.type
    $cmdArgs = if ($Command.args) { $Command.args } else { @{} }

    switch ($type) {
        'ping' { return @{ ok = $true; pong = $true; time = (Get-Date).ToString('o') } }

        'info' { return [ordered]@{ ok = $true; info = (Get-SystemInfo) } }

        'screenshot' {
            $window = if ($cmdArgs.window) { [string]$cmdArgs.window } else { $null }
            if ($window -and $window -ne 'primary') {
                $wins = @(Find-Windows $window)
                if (-not $wins) { throw "Окно не найдено: $window" }
                $win = $wins | Sort-Object { $_.height * $_.width } -Descending | Select-Object -First 1
                Start-Sleep -Milliseconds 300
                $rect = New-Object System.Drawing.Rectangle($win.left, $win.top, [math]::Max(1, $win.width), [math]::Max(1, $win.height))
                $bmp = Capture-Rect $rect
            } else {
                $bmp = Capture-Rect ([System.Windows.Forms.Screen]::PrimaryScreen.Bounds)
            }
            return [ordered]@{
                ok = $true
                image_base64 = Encode-Bitmap $bmp
                window = if ($window) { $window } else { 'primary_screen' }
            }
        }

        'video' {
            return Capture-Video ([int]$cmdArgs.seconds) ([int]$cmdArgs.fps) ([int]$cmdArgs.width) ([int]$cmdArgs.height)
        }

        'windows' {
            $match = if ($cmdArgs.match) { [string]$cmdArgs.match } else { $null }
            $wins = @(Find-Windows $match)
            return [ordered]@{ ok = $true; count = $wins.Count; windows = $wins }
        }

        'focus' {
            $win = Focus-Window ([string]$cmdArgs.match)
            return [ordered]@{ ok = $true; focused = $win }
        }

        'activate_desktop' {
            return Activate-DesktopWindow ([string]$cmdArgs.match)
        }

        'launch' {
            return Launch-Program ([string]$cmdArgs.program) ([string]$cmdArgs.arguments) ([string]$cmdArgs.working_dir)
        }

        'kill' {
            return Kill-Process ([string]$cmdArgs.target)
        }

        'processes' {
            return Get-ProcessList
        }

        'input' {
            $action = [string]$cmdArgs.action
            switch ($action) {
                'mouse_move' {
                    if ($cmdArgs.relative -eq $true) {
                        return Move-MouseRelative ([int]$cmdArgs.x) ([int]$cmdArgs.y) ([int]$cmdArgs.steps)
                    }
                    return Move-MouseAbsolute ([int]$cmdArgs.x) ([int]$cmdArgs.y) ([int]$cmdArgs.steps)
                }
                'mouse_click' { return Click-Mouse ([string]$cmdArgs.button) ([int]$cmdArgs.count) }
                'mouse_drag' { return Drag-Mouse ([int]$cmdArgs.x) ([int]$cmdArgs.y) ([int]$cmdArgs.duration_ms) }
                'key_press' { return Press-Key ([string]$cmdArgs.key) ([int]$cmdArgs.count) }
                'key_type' { return Type-Text ([string]$cmdArgs.text) }
                'scroll' { return Scroll-Mouse ([int]$cmdArgs.delta) ([int]$cmdArgs.x) ([int]$cmdArgs.y) }
                default { throw "Неизвестное действие: $action" }
            }
        }

        'exec' {
            $t = 120
            if ($cmdArgs.timeout) { $t = Clamp-Int ([int]$cmdArgs.timeout) 1 900 }
            return (Run-Exec ([string]$cmdArgs.command) $t)
        }

        'read' { return Read-FileText ([string]$cmdArgs.path) }

        'write' {
            if ($cmdArgs.file) {
                $local = [string]$cmdArgs.file
                if (-not (Test-Path -LiteralPath $local)) { throw "Локальный файл не найден: $local" }
                $text = Get-Content -LiteralPath $local -Raw -Encoding UTF8
            } else {
                $text = [string]$cmdArgs.content
            }
            return Write-FileText ([string]$cmdArgs.path) $text
        }

        'list' { return List-Directory ([string]$cmdArgs.path) }

        'clipboard' {
            Set-Clipboard -Value ([string]$cmdArgs.text)
            $value = Get-Clipboard -Raw -ErrorAction SilentlyContinue
            return [ordered]@{ ok = $true; length = if ($value) { $value.Length } else { 0 }; text = $value }
        }

        'notify' {
            $msg = [string]$cmdArgs.message
            if (-not $msg) { throw 'Не задано message' }
            try {
                $ni = New-Object System.Windows.Forms.NotifyIcon
                $ni.Icon = [System.Drawing.SystemIcons]::Information
                $ni.Visible = $true
                $ni.ShowBalloonTip(3000, 'BAKroom Remote Agent', $msg, [System.Windows.Forms.ToolTipIcon]::Info)
                Start-Sleep -Milliseconds 1500
                $ni.Visible = $false
                $ni.Dispose()
            } catch { }
            return @{ ok = $true; notified = $msg }
        }

        default { return @{ ok = $false; error = "Неизвестная команда: $type" } }
    }
}

# --- подключение и главный цикл --------------------------------------------
# При каждой попытке перечитываем конфиг: если песочница/реле сменилось,
# agent сам обновляет Relay/Token и подключается к новому адресу без перезапуска.
$connected = $false
$attempts = 0
while (-not $connected) {
    $attempts++
    Get-Config
    if (-not $script:Relay -or -not $script:Token) {
        Write-Log "В конфиге нет Relay/Token — ждем $script:ConfigFile"
        Start-Sleep -Seconds 3
        continue
    }
    try {
        $hello = @{ agent_id = $AgentId; info = @{ start = (Get-Date).ToString('o'); pid = $PID; version = $script:Version } }
        [void](Invoke-RelayPost '/agent/hello' $hello)
        $connected = $true
        Write-Log "Подключено к реле $script:Relay как '$AgentId' (попытка $attempts). Computer Use готов."
    } catch {
        Write-Log ("Нет связи с реле: " + $_.Exception.Message)
        if ($attempts % 10 -eq 0) { Start-Sleep -Seconds 5 } else { Start-Sleep -Seconds 3 }
    }
}

try {
    while ($true) {
        try {
            $poll = Invoke-RelayGet ("/agent/poll?agent_id=" + [Uri]::EscapeDataString($AgentId))
            if ($poll -and $poll.cmd) {
                $c = $poll.cmd
                Write-Log ("Команда: " + $c.type + " [" + $c.id + "]")
                $result = @{ ok = $false; error = 'unknown' }
                try {
                    $result = Execute-Command $c
                } catch {
                    $result = @{ ok = $false; error = $_.Exception.Message }
                    Write-Log ("Ошибка: " + $_.Exception.Message)
                }
                try {
                    [void](Invoke-RelayPost '/agent/result' @{ cmd_id = $c.id; result = $result })
                } catch {
                    Write-Log ("Не удалось отправить результат: " + $_.Exception.Message)
                }
                continue
            }
        } catch {
            Write-Log ("Ошибка опроса: " + $_.Exception.Message)
            # Перечитаем конфиг и заново подключимся к реле: если песочница
            # перезапустилась (или реле умерло), agent сам вернётся к новому адресу.
            try {
                Get-Config
                $retryHello = @{ agent_id = $AgentId; info = @{ start = (Get-Date).ToString('o'); pid = $PID; version = $script:Version } }
                while ($true) {
                    try {
                        [void](Invoke-RelayPost '/agent/hello' $retryHello)
                        Write-Log "Повторное подключение к реле $script:Relay выполнено."
                        break
                    } catch {
                        try { Get-Config } catch { }
                        Start-Sleep -Seconds 3
                    }
                }
            } catch {
                Start-Sleep -Seconds 2
            }
        }
        Start-Sleep -Milliseconds ([int]($PollSeconds * 1000))
    }
} finally {
    Write-Log 'Агент остановлен.'
}
