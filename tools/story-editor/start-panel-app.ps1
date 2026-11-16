<#
.SYNOPSIS
  剧情工坊 JSON 面板 - 独立窗口启动器（App 模式）

.DESCRIPTION
  双击 start-panel-app.vbs（或运行本文件）后：
    1. 后台隐藏启动 node server.js，读出服务真实端口（端口被占时服务会自动 +1）；
    2. 用 Edge / Chrome 的 App 模式打开面板（无地址栏、独立任务栏按钮的窗口）；
       浏览器数据放在本目录的 .app-profile 里，与日常浏览器互不干扰；
    3. 关闭面板窗口后自动停止 node 服务，不留后台进程。

  说明：本文件必须保持 UTF-8 with BOM 编码，否则 Windows PowerShell 5.1
  会把中文读成乱码。日志写在 .app-logs 目录，出问题时先看 launcher.log。

.NOTES
  这是「零改动」的轻量壳：面板本身仍是原来的静态页面 + 本地 node 服务。
  需要装 Node.js；独立窗口用系统里已有的 Edge（没有则退回 Chrome）。
#>

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

# ---- 路径与常量 ------------------------------------------------------------
$scriptDir = $PSScriptRoot
if ([string]::IsNullOrEmpty($scriptDir)) {
  if ($MyInvocation.MyCommand.Path) { $scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path }
  else { $scriptDir = (Get-Location).Path }
}

$serverJs    = Join-Path $scriptDir 'server.js'
$logDir      = Join-Path $scriptDir '.app-logs'
$profileDir  = Join-Path $scriptDir '.app-profile'
$outLog      = Join-Path $logDir 'server.out.log'
$errLog      = Join-Path $logDir 'server.err.log'
$launcherLog = Join-Path $logDir 'launcher.log'
$pidFile     = Join-Path $logDir 'node.pid'
$urlFile     = Join-Path $logDir 'server.url'
$mutexName   = 'Local\StoryEditorPanelApp'
$panelTitleKey = '剧情工坊'

$utf8NoBom = New-Object System.Text.UTF8Encoding($false)

# 供 Pump-ServerOutput / Flush-ServerLogs 使用的脚本级状态
$script:nodeProc = $null
$script:outTask  = $null
$script:errTask  = $null
$script:outBuf   = New-Object System.Text.StringBuilder
$script:errBuf   = New-Object System.Text.StringBuilder
$script:serverUrl = $null
$script:browserName = ''

# ---- 小工具 ----------------------------------------------------------------
function Write-LauncherLog {
  param([string]$Message)
  try {
    if (-not (Test-Path -LiteralPath $logDir)) { New-Item -ItemType Directory -Path $logDir -Force | Out-Null }
    $line = '[{0}] {1}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Message
    Add-Content -LiteralPath $launcherLog -Value $line -Encoding UTF8
  } catch { }
}

function Show-LauncherError {
  param([string]$Message)
  Write-LauncherLog ('ERROR: ' + $Message)
  $title = '剧情工坊 · 启动失败'
  try {
    Add-Type -AssemblyName System.Windows.Forms -ErrorAction Stop
    [void][System.Windows.Forms.MessageBox]::Show(
      $Message, $title,
      [System.Windows.Forms.MessageBoxButtons]::OK,
      [System.Windows.Forms.MessageBoxIcon]::Error)
  } catch {
    try {
      $safe = ($Message -replace '[\r\n]+', ' ' -replace '"', "'")
      Start-Process -FilePath 'mshta.exe' -ArgumentList ('javascript:alert("' + $safe + '");close()') | Out-Null
    } catch { }
  }
}

# 非阻塞地把 node 已输出的行读进来（同时写日志 + 找服务地址）
function Pump-ServerOutput {
  try {
    if ($script:outTask) {
      if ($script:outTask.IsCompleted) {
        $line = $script:outTask.Result
        if ($null -eq $line) {
          $script:outTask = $null
        } else {
          [void]$script:outBuf.AppendLine($line)
          if (-not $script:serverUrl) {
            $m = [regex]::Match($line, 'http://127\.0\.0\.1:\d+/')
            if ($m.Success) { $script:serverUrl = $m.Value }
          }
          $script:outTask = $script:nodeProc.StandardOutput.ReadLineAsync()
        }
      }
    }
    if ($script:errTask) {
      if ($script:errTask.IsCompleted) {
        $line = $script:errTask.Result
        if ($null -eq $line) {
          $script:errTask = $null
        } else {
          [void]$script:errBuf.AppendLine($line)
          $script:errTask = $script:nodeProc.StandardError.ReadLineAsync()
        }
      }
    }
  } catch { }
}

function Flush-ServerLogs {
  try {
    if ($script:outBuf -and $script:outBuf.Length -gt 0) {
      [System.IO.File]::WriteAllText($outLog, $script:outBuf.ToString(), $utf8NoBom)
    }
  } catch { }
  try {
    if ($script:errBuf -and $script:errBuf.Length -gt 0) {
      [System.IO.File]::WriteAllText($errLog, $script:errBuf.ToString(), $utf8NoBom)
    }
  } catch { }
}

function Get-ServerOutputTail {
  param([int]$MaxChars = 1200)
  $text = ''
  if ($script:errBuf) { $text = $script:errBuf.ToString().Trim() }
  if ($script:outBuf) { $outText = $script:outBuf.ToString().Trim(); if ($outText) { $text = ($text + "`n" + $outText).Trim() } }
  if ($text.Length -gt $MaxChars) { $text = $text.Substring($text.Length - $MaxChars) }
  return $text
}

function Find-NodeExe {
  $cmd = Get-Command node.exe -ErrorAction SilentlyContinue
  if ($cmd -and $cmd.Source) { return $cmd.Source }

  $candidates = New-Object System.Collections.Generic.List[string]
  if ($env:ProgramFiles) { [void]$candidates.Add((Join-Path $env:ProgramFiles 'nodejs\node.exe')) }
  $pf86 = [Environment]::GetEnvironmentVariable('ProgramFiles(x86)')
  if ($pf86) { [void]$candidates.Add((Join-Path $pf86 'nodejs\node.exe')) }
  if ($env:LOCALAPPDATA) { [void]$candidates.Add((Join-Path $env:LOCALAPPDATA 'Programs\nodejs\node.exe')) }
  if ($env:NVM_SYMLINK) { [void]$candidates.Add((Join-Path $env:NVM_SYMLINK 'node.exe')) }
  if ($env:APPDATA) { [void]$candidates.Add((Join-Path $env:APPDATA 'nvm\nodejs\node.exe')) }

  foreach ($c in $candidates) {
    if ($c -and (Test-Path -LiteralPath $c)) { return $c }
  }
  return $null
}

function Find-BrowserExe {
  foreach ($name in @('msedge.exe', 'chrome.exe')) {
    foreach ($root in @(
        "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\$name",
        "HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\$name")) {
      try {
        $key = Get-Item -LiteralPath $root -ErrorAction Stop
        $path = $key.GetValue('')
        if ($path -and (Test-Path -LiteralPath $path)) { return $path }
      } catch { }
    }
  }

  $list = New-Object System.Collections.Generic.List[string]
  $pf86 = [Environment]::GetEnvironmentVariable('ProgramFiles(x86)')
  if ($pf86) {
    [void]$list.Add((Join-Path $pf86 'Microsoft\Edge\Application\msedge.exe'))
    [void]$list.Add((Join-Path $pf86 'Google\Chrome\Application\chrome.exe'))
  }
  if ($env:ProgramFiles) {
    [void]$list.Add((Join-Path $env:ProgramFiles 'Microsoft\Edge\Application\msedge.exe'))
    [void]$list.Add((Join-Path $env:ProgramFiles 'Google\Chrome\Application\chrome.exe'))
  }
  if ($env:LOCALAPPDATA) {
    [void]$list.Add((Join-Path $env:LOCALAPPDATA 'Google\Chrome\Application\chrome.exe'))
  }

  foreach ($p in $list) {
    if ($p -and (Test-Path -LiteralPath $p)) { return $p }
  }
  return $null
}

# 用 App 窗口标题判断面板窗口是否还开着（兼容「窗口被交给已有浏览器进程」的情况）
function Get-PanelWindowProcesses {
  if (-not $script:browserName) { return @() }
  try {
    return @(Get-Process -Name $script:browserName -ErrorAction SilentlyContinue |
      Where-Object { $_.MainWindowTitle -and ($_.MainWindowTitle.IndexOf($panelTitleKey) -ge 0) })
  } catch {
    return @()
  }
}

# 上次如果异常退出（比如关窗口时启动器被杀），清理残留的 node。
# 只清理「记录的 PID 还活着 + 进程名是 node + 记录的地址确实是本面板」的情况，避免误杀。
function Stop-StaleNode {
  if (-not (Test-Path -LiteralPath $pidFile)) { return }
  $oldPid = 0
  $oldUrl = ''
  try { $oldPid = [int](Get-Content -LiteralPath $pidFile -ErrorAction Stop | Select-Object -First 1) } catch { }
  try { if (Test-Path -LiteralPath $urlFile) { $oldUrl = (Get-Content -LiteralPath $urlFile -ErrorAction Stop | Select-Object -First 1).Trim() } } catch { }

  if ($oldPid -gt 0) {
    $proc = Get-Process -Id $oldPid -ErrorAction SilentlyContinue
    if ($proc -and ($proc.ProcessName -like 'node*')) {
      $isOurPanel = $false
      if ($oldUrl -like 'http://127.0.0.1:*') {
        try {
          $resp = Invoke-WebRequest -UseBasicParsing -Uri $oldUrl -TimeoutSec 2
          if ($resp.Content -and ($resp.Content.IndexOf($panelTitleKey) -ge 0)) { $isOurPanel = $true }
        } catch {
          # 连不上：很可能是上次残留的挂起进程，且 PID 记录只有本启动器会写
          $isOurPanel = $true
        }
      } else {
        $isOurPanel = $true
      }
      if ($isOurPanel) {
        Write-LauncherLog ('停止上次残留的 node 进程 ' + $oldPid)
        Stop-Process -Id $oldPid -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 400
      }
    }
  }
  Remove-Item -LiteralPath $pidFile -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath $urlFile -Force -ErrorAction SilentlyContinue
}

# ---- 主流程 ----------------------------------------------------------------
$mutex = $null
$edgeProc = $null

try {
  if (-not (Test-Path -LiteralPath $logDir)) { New-Item -ItemType Directory -Path $logDir -Force | Out-Null }
  if (Test-Path -LiteralPath $launcherLog) {
    if ((Get-Item -LiteralPath $launcherLog).Length -gt 262144) {
      Remove-Item -LiteralPath $launcherLog -Force -ErrorAction SilentlyContinue
    }
  }
  Write-LauncherLog '启动器启动'

  if (-not (Test-Path -LiteralPath $serverJs)) {
    Show-LauncherError ('找不到 server.js：' + $serverJs)
    exit 1
  }

  # 单实例：已经开着就直接退出，避免起第二个服务
  $mutex = New-Object System.Threading.Mutex($false, $mutexName)
  $owned = $false
  try { $owned = $mutex.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $owned = $true }
  if (-not $owned) {
    Write-LauncherLog '已有面板实例在运行，本次启动忽略'
    $mutex.Dispose()
    $mutex = $null
    exit 0
  }

  Stop-StaleNode

  $node = Find-NodeExe
  if (-not $node) {
    Show-LauncherError ("没有找到 Node.js。请先安装 Node.js 后再启动面板：`n`nhttps://nodejs.org/`n`n（安装时保持默认选项，装完重新双击 start-panel-app.vbs 即可。）")
    exit 1
  }
  Write-LauncherLog ('node: ' + $node)

  Remove-Item -LiteralPath $outLog, $errLog -Force -ErrorAction SilentlyContinue

  # 用 .NET 进程管道读输出：node 运行时它的重定向文件会被独占，读不到，只能读管道
  $psi = New-Object System.Diagnostics.ProcessStartInfo
  $psi.FileName = $node
  $psi.Arguments = 'server.js'
  $psi.WorkingDirectory = $scriptDir
  $psi.UseShellExecute = $false
  $psi.CreateNoWindow = $true
  $psi.RedirectStandardOutput = $true
  $psi.RedirectStandardError = $true
  $psi.StandardOutputEncoding = $utf8NoBom
  $psi.StandardErrorEncoding = $utf8NoBom

  $nodeProc = New-Object System.Diagnostics.Process
  $nodeProc.StartInfo = $psi
  [void]$nodeProc.Start()
  $script:nodeProc = $nodeProc
  $script:outTask = $nodeProc.StandardOutput.ReadLineAsync()
  $script:errTask = $nodeProc.StandardError.ReadLineAsync()
  Set-Content -LiteralPath $pidFile -Value ([string]$nodeProc.Id) -Encoding ASCII
  Write-LauncherLog ('node PID: ' + $nodeProc.Id)

  # 等服务打印真实地址（默认 8735，被占会自动 +1）
  $deadline = (Get-Date).AddSeconds(30)
  while ((Get-Date) -lt $deadline) {
    Pump-ServerOutput
    if ($script:serverUrl) { break }
    if ($nodeProc.HasExited) { break }
    Start-Sleep -Milliseconds 150
  }

  if (-not $script:serverUrl) {
    Pump-ServerOutput
    Flush-ServerLogs
    $detail = Get-ServerOutputTail
    if (-not $detail) { $detail = '（服务没有输出任何日志，可能是 node 版本过旧或被杀毒软件拦截。）' }
    Show-LauncherError ("本地服务没有启动成功。`n`n日志（.app-logs）：`n" + $detail)
    exit 1
  }
  $url = $script:serverUrl
  Set-Content -LiteralPath $urlFile -Value $url -Encoding ASCII
  Write-LauncherLog ('服务地址: ' + $url)

  $browser = Find-BrowserExe
  if (-not $browser) {
    Show-LauncherError "没有找到 Microsoft Edge 或 Google Chrome。`n`n独立窗口模式需要一个基于 Chromium 的浏览器作为外壳，请安装 Edge 后重试。"
    exit 1
  }
  $script:browserName = [System.IO.Path]::GetFileNameWithoutExtension($browser)
  Write-LauncherLog ('browser: ' + $browser)

  if (-not (Test-Path -LiteralPath $profileDir)) {
    New-Item -ItemType Directory -Path $profileDir -Force | Out-Null
  }
  # 首次运行（配置目录里还没有 Local State）才指定窗口大小，之后交给浏览器记住窗口位置
  $firstRun = -not (Test-Path -LiteralPath (Join-Path $profileDir 'Local State'))

  $edgeArgs = @(
    ('--app=' + $url),
    ('--user-data-dir="' + $profileDir + '"'),
    '--no-first-run',
    '--no-default-browser-check',
    '--disable-background-mode',
    '--disable-session-crashed-bubble',
    '--disable-features=msEdgeFirstRunExperience'
  )
  if ($firstRun) { $edgeArgs += '--window-size=1600,1000' }

  $edgeProc = Start-Process -FilePath $browser -ArgumentList $edgeArgs -PassThru
  Write-LauncherLog ('browser PID: ' + $edgeProc.Id)

  # App 窗口可能被交给同配置目录里已有的浏览器进程，那样本进程会立刻退出
  Start-Sleep -Milliseconds 1500
  if ($edgeProc.HasExited) {
    Write-LauncherLog '浏览器把窗口交给了已有进程，改用窗口标题等待'
    $edgeProc = $null
  }

  if ($edgeProc) {
    while (-not $edgeProc.HasExited) {
      Pump-ServerOutput
      Start-Sleep -Milliseconds 250
    }
    Pump-ServerOutput
    Write-LauncherLog '面板窗口已关闭'
  } else {
    # 兜底：等到面板窗口出现、再等到它消失
    $appeared = $false
    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-Date) -lt $deadline) {
      Pump-ServerOutput
      if (@(Get-PanelWindowProcesses).Count -gt 0) { $appeared = $true; break }
      Start-Sleep -Milliseconds 300
    }
    if (-not $appeared) {
      Flush-ServerLogs
      Show-LauncherError ("独立窗口没有成功打开。`n`n仍然可以双击 start-panel.cmd 用普通浏览器打开面板。")
      exit 1
    }
    while (@(Get-PanelWindowProcesses).Count -gt 0) {
      Pump-ServerOutput
      Start-Sleep -Milliseconds 400
    }
    Pump-ServerOutput
    Write-LauncherLog '面板窗口已关闭'
  }

} catch {
  Pump-ServerOutput
  Flush-ServerLogs
  Show-LauncherError ('启动器出错：' + $_.Exception.Message + "`n`n详情见 .app-logs\launcher.log")
} finally {
  # 收尾：把 node 剩余输出读干净、落盘日志、停服务
  try {
    $drainDeadline = (Get-Date).AddSeconds(2)
    while ((Get-Date) -lt $drainDeadline -and ($script:outTask -or $script:errTask)) {
      Pump-ServerOutput
      Start-Sleep -Milliseconds 100
    }
  } catch { }
  Flush-ServerLogs

  if ($script:nodeProc) {
    try {
      if (-not $script:nodeProc.HasExited) {
        Stop-Process -Id $script:nodeProc.Id -Force -ErrorAction SilentlyContinue
      }
    } catch { }
    Write-LauncherLog '已停止 node 服务'
  }
  Remove-Item -LiteralPath $pidFile -Force -ErrorAction SilentlyContinue
  Remove-Item -LiteralPath $urlFile -Force -ErrorAction SilentlyContinue
  if ($mutex) {
    try { $mutex.ReleaseMutex() } catch { }
    try { $mutex.Dispose() } catch { }
  }
  Write-LauncherLog '启动器退出'
}
