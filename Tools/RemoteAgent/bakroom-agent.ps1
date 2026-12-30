<#
.SYNOPSIS
BAKroom Remote Agent — мост между твоим Windows-ПК и агентом Arena.

Запускается на твоём ПК, сам выходит наружу к реле (NAT не мешает),
принимает команды и возвращает результат: скриншоты, логи, инфо о железе,
запуск Unity в batchmode, чтение/запись файлов строго внутри ProjectRoot.

Зависимостей нет: PowerShell 5.1 + .NET Framework, встроенные в Windows 10/11.
Ничего не ставит в автозагрузку, не меняет реестр, не требует прав админа.

ЗАПУСК (в PowerShell, в папке проекта):
  powershell -ExecutionPolicy Bypass -File .\Tools\RemoteAgent\bakroom-agent.ps1 `
      -Relay "https://ПОРТ-ПЕСОЧНИЦА.e2b.app" `
      -Token "ТОКЕН" `
      -ProjectRoot "C:\путь\к\BAKroom"

Остановка: Ctrl+C или закрыть окно PowerShell.
#>
param(
    [Parameter(Mandatory = $true)][string]$Relay,
    [Parameter(Mandatory = $true)][string]$Token,
    [Parameter(Mandatory = $true)][string]$ProjectRoot,
    [string]$AgentId = $env:COMPUTERNAME,
    [double]$PollSeconds = 1.2
)

$ErrorActionPreference = 'Stop'
$script:Version = '1.0'
$script:Relay = $Relay.TrimEnd('/')
$script:Headers = @{ 'X-BAKroom-Token' = $Token }
$script:Root = [IO.Path]::GetFullPath($ProjectRoot).TrimEnd('\')
$script:LogPath = Join-Path $env:TEMP 'bakroom-agent.log'
$script:ExecSync = New-Object Object

function Clamp-Int([int]$Value, [int]$Min, [int]$Max) {
    if ($Value -lt $Min) { return $Min }
    if ($Value -gt $Max) { return $Max }
    return $Value
}

if (-not (Test-Path -LiteralPath $script:Root -PathType Container)) {
    throw "ProjectRoot не найден: $($script:Root)"
}

function Write-Log([string]$Message) {
    $line = ('[{0}] {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Message)
    Write-Host $line
    try { Add-Content -LiteralPath $script:LogPath -Value $line -Encoding UTF8 } catch { }
}

function Invoke-RelayGet([string]$Path) {
    return Invoke-RestMethod -Uri ($script:Relay + $Path) -Method Get -Headers $script:Headers -TimeoutSec 45
}

function Invoke-RelayPost([string]$Path, $BodyObject) {
    $json = ConvertTo-Json -InputObject $BodyObject -Depth 8 -Compress
    return Invoke-RestMethod -Uri ($script:Relay + $Path) -Method Post -Headers $script:Headers `
        -ContentType 'application/json; charset=utf-8' -Body $json -TimeoutSec 60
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

function Find-UnityEditor {
    $found = @()
    $roots = @(
        'C:\Program Files\Unity\Hub\Editor',
        (Join-Path $env:LOCALAPPDATA 'Unity\Hub\Editor'),
        'C:\Program Files\Unity\Editor',
        'D:\Unity\Hub\Editor'
    )
    foreach ($r in $roots) {
        if (Test-Path -LiteralPath $r) {
            $found += Get-ChildItem -LiteralPath $r -Filter 'Unity.exe' -Recurse -ErrorAction SilentlyContinue |
                ForEach-Object { $_.FullName }
        }
    }
    $regRoots = @(
        'HKLM:\SOFTWARE\Unity Technologies\Installer',
        'HKCU:\SOFTWARE\Unity Technologies\Installer'
    )
    foreach ($rr in $regRoots) {
        if (Test-Path -LiteralPath $rr) {
            Get-ChildItem -LiteralPath $rr -ErrorAction SilentlyContinue | ForEach-Object {
                $loc = (Get-ItemProperty -LiteralPath $_.PSPath -ErrorAction SilentlyContinue).Location
                if ($loc) {
                    $cand = Join-Path $loc 'Editor\Unity.exe'
                    if (Test-Path -LiteralPath $cand) { $found += $cand }
                }
            }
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
    $disk = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='C:'"
    return [ordered]@{
        agent_version = $script:Version
        computer = $env:COMPUTERNAME
        user = $env:USERNAME
        os = "$($os.Caption) ($($os.Version))"
        cpu = if ($cpu) { $cpu.Name } else { 'unknown' }
        cores = if ($cpu) { $cpu.NumberOfCores } else { $null }
        ram_gb = [math]::Round($os.TotalVisibleMemorySize / 1MB, 1)
        free_ram_gb = [math]::Round($os.FreePhysicalMemory / 1MB, 1)
        c_free_gb = if ($disk) { [math]::Round($disk.FreeSpace / 1GB, 1) } else { $null }
        gpus = $gpus
        unity_editors = @(Find-UnityEditor)
        project_root = $script:Root
        python = @(Get-Command python, py -ErrorAction SilentlyContinue | ForEach-Object { $_.Source })
        gh = @(Get-Command gh -ErrorAction SilentlyContinue | ForEach-Object { $_.Source })
        display = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds.ToString()
    }
}

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public class BAKroomWin32 {
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
}
'@

function Take-Screenshot([string]$WindowHint) {
    $rect = $null
    if ($WindowHint -and $WindowHint.ToLowerInvariant() -eq 'unity') {
        $proc = Get-Process -ErrorAction SilentlyContinue |
            Where-Object { $_.MainWindowHandle -ne 0 -and $_.ProcessName -match 'Unity|UnrealEditor' } |
            Select-Object -First 1
        if ($proc) {
            $r = New-Object BAKroomWin32+RECT
            if ([BAKroomWin32]::GetWindowRect($proc.MainWindowHandle, [ref]$r)) {
                $w = [math]::Max(1, $r.Right - $r.Left)
                $h = [math]::Max(1, $r.Bottom - $r.Top)
                $rect = New-Object System.Drawing.Rectangle($r.Left, $r.Top, $w, $h)
            }
        }
    }
    if (-not $rect) { $rect = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds }

    $bmp = New-Object System.Drawing.Bitmap($rect.Width, $rect.Height)
    $gfx = [System.Drawing.Graphics]::FromImage($bmp)
    $ms = New-Object System.IO.MemoryStream
    try {
        $gfx.CopyFromScreen($rect.Location, [System.Drawing.Point]::Empty, $rect.Size)
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        return [ordered]@{
            ok = $true
            image_base64 = [Convert]::ToBase64String($ms.ToArray())
            width = $rect.Width
            height = $rect.Height
            captured = if ($WindowHint) { $WindowHint } else { 'primary_screen' }
        }
    } finally {
        $gfx.Dispose(); $bmp.Dispose(); $ms.Dispose()
    }
}

function Run-Exec([string]$CommandText, [int]$TimeoutSec) {
    if ([string]::IsNullOrWhiteSpace($CommandText)) { throw 'Пустая команда' }
    # Защита от случайных деструктивных действий
    if ($CommandText -match '(?i)(Remove-Item\s+.*-Recurse|rmdir\s+/s|del\s+/f\s+/s|format\s+[a-z]:|diskpart|shutdown|Stop-Computer|Restart-Computer|reg\s+delete)') {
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
    $psi.StandardOutputEncoding = [Console]::OutputEncoding
    $psi.StandardErrorEncoding = [Console]::OutputEncoding

    $proc = New-Object System.Diagnostics.Process
    $proc.StartInfo = $psi
    $sbOut = New-Object System.Text.StringBuilder
    $sbErr = New-Object System.Text.StringBuilder
    $handlerOut = [System.Diagnostics.DataReceivedEventHandler] {
        param($s, $e)
        if ($e.Data -ne $null) { lock ($script:ExecSync) { [void]$sbOut.AppendLine($e.Data) } }
    }
    $handlerErr = [System.Diagnostics.DataReceivedEventHandler] {
        param($s, $e)
        if ($e.Data -ne $null) { lock ($script:ExecSync) { [void]$sbErr.AppendLine($e.Data) } }
    }
    $proc.add_OutputDataReceived($handlerOut)
    $proc.add_ErrorDataReceived($handlerErr)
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

function Run-UnityBatch([string]$Method, [int]$TimeoutSec) {
    $unity = @(Find-UnityEditor) | Select-Object -First 1
    if (-not $unity) {
        return @{ ok = $false; error = 'Unity.exe не найден. Укажи путь в Find-UnityEditor или установи Unity Hub.' }
    }
    $logDir = Join-Path $script:Root 'Logs'
    if (-not (Test-Path -LiteralPath $logDir)) { New-Item -ItemType Directory -Path $logDir | Out-Null }
    $logFile = Join-Path $logDir 'remote-unity.log'
    $cmdLine = '"' + $unity + '" -batchmode -projectPath "' + $script:Root + '" -executeMethod "' + $Method + '" -logFile "' + $logFile + '" -quit'
    $res = Run-Exec $cmdLine $TimeoutSec
    $tail = ''
    if (Test-Path -LiteralPath $logFile) {
        $tail = (Get-Content -LiteralPath $logFile -Tail 120 -ErrorAction SilentlyContinue) -join "`n"
    }
    $res['unity'] = $unity
    $res['log_tail'] = $tail
    return $res
}

function Execute-Command($Command) {
    $type = [string]$Command.type
    $cmdArgs = if ($Command.args) { $Command.args } else { @{} }
    switch ($type) {
        'ping' { return @{ ok = $true; pong = $true; time = (Get-Date).ToString('o') } }
        'info' { return @{ ok = $true; info = (Get-SystemInfo) } }
        'screenshot' { return (Take-Screenshot ([string]$cmdArgs.window)) }
        'exec' {
            $t = 120
            if ($cmdArgs.timeout) { $t = Clamp-Int ([int]$cmdArgs.timeout) 1 900 }
            return (Run-Exec ([string]$cmdArgs.command) $t)
        }
        'read' {
            $p = Resolve-SafePath ([string]$cmdArgs.path)
            if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { throw "Файл не найден: $p" }
            $text = Get-Content -LiteralPath $p -Raw -Encoding UTF8
            return @{ ok = $true; path = $p; length = $text.Length; content = $text }
        }
        'write' {
            $p = Resolve-SafePath ([string]$cmdArgs.path)
            $dir = [IO.Path]::GetDirectoryName($p)
            if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
            [IO.File]::WriteAllText($p, [string]$cmdArgs.content, (New-Object System.Text.UTF8Encoding($false)))
            return @{ ok = $true; path = $p; bytes = (Get-Item -LiteralPath $p).Length }
        }
        'unity_batch' {
            $t = 600
            if ($cmdArgs.timeout) { $t = Clamp-Int ([int]$cmdArgs.timeout) 10 1800 }
            return (Run-UnityBatch ([string]$cmdArgs.method) $t)
        }
        default { return @{ ok = $false; error = "Неизвестная команда: $type" } }
    }
}

# --- Подключение к реле ---
Write-Log "BAKroom Remote Agent $($script:Version) | relay=$($script:Relay) | root=$($script:Root)"
$hello = @{ agent_id = $AgentId; info = @{ start = (Get-Date).ToString('o'); pid = $PID } }
$connected = $false
while (-not $connected) {
    try {
        [void](Invoke-RelayPost '/agent/hello' $hello)
        $connected = $true
        Write-Log "Подключено к реле как '$AgentId'. Ожидание команд..."
    } catch {
        Write-Log ("Нет связи с реле: " + $_.Exception.Message)
        Start-Sleep -Seconds 3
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
            Start-Sleep -Seconds 2
        }
        Start-Sleep -Milliseconds ([int]($PollSeconds * 1000))
    }
} finally {
    Write-Log 'Агент остановлен.'
}
