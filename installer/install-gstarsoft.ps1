# cad-mcp-for-gstarsoft 安装器 · 序22 ㉑（SDP §7.1.6）
# 一键安装：检测浩辰版本 → 部署 → 写注册表键 → 四宿主接线
# 用法：powershell -ExecutionPolicy Bypass -File install-gstarsoft.ps1 [-Shell gcad26] [-SourceDir <zip解压根>]
# 键位口径（闸门期+真机 2026-12-03 实测）：HKCU\Software\Gstarsoft\GstarCAD\<Rver>\zh-CN\Applications\<name>
#   LOADER=<gcadXX.dll 绝对路径>  MANAGED=1 (DWORD)  DESCRIPTION=<desc>
# 禁用路径（2026-11-30 实测）：Startup 组机制（崩溃）——本脚本永不触碰
param(
    [ValidateSet("gcad23", "gcad2425", "gcad26")]
    [string]$Shell = "gcad26",
    [string]$SourceDir = ""   # 空=仓库开发布局（shells/<shell>/bin/... + server exe）
)

$ErrorActionPreference = "Stop"
$Root = "HKCU:\Software\Gstarsoft\GstarCAD"
$DeployRoot = Join-Path $env:LOCALAPPDATA "cad-mcp-gstarsoft\deploy"
$AppKey = "cad-mcp-gstarsoft"

Write-Host "=== cad-mcp-for-gstarsoft installer (shell=$Shell) ==="

# ── ① 浩辰进程检测（DLL 锁定防护）──
$gcad = Get-Process gcad -ErrorAction SilentlyContinue
if ($gcad) {
    Write-Warning "GStarCAD 正在运行 (pid=$($gcad.Id))——部署文件可能被锁定；建议先关闭浩辰再安装"
}

# ── ② 源定位 ──
if ($SourceDir -eq "") {
    # 开发布局默认
    $repoRoot = Split-Path -Parent $PSScriptRoot
    $dllSrc = Join-Path $repoRoot "shells\$Shell\bin\Release\net8.0-windows\$Shell.dll"
    if ($Shell -eq "gcad23") { $dllSrc = Join-Path $repoRoot "shells\$Shell\bin\Release\$Shell.dll" }
    $serverSrc = Join-Path $repoRoot "src\CadMcp.Server\bin\Release\net8.0\CadMcp.Server.dll"
    $serverExe = Join-Path $repoRoot "src\CadMcp.Server\bin\Release\net8.0\CadMcp.Server.exe"
} else {
    # 发布 zip 布局（pack 脚本产物——序25 定稿后对齐）
    $dllSrc = Join-Path $SourceDir "shells\$Shell.dll"
    $serverSrc = Join-Path $SourceDir "server\CadMcp.Server.dll"
    $serverExe = Join-Path $SourceDir "server\CadMcp.Server.exe"
}
foreach ($f in @($dllSrc, $serverSrc)) {
    if (-not (Test-Path $f)) { throw "源文件缺失: $f（#51 教训——缺件必须显式报错，不得静默）" }
}
Write-Host "① 源就绪: $dllSrc"

# ── ③ 部署（隔离目录——§7.1.2④ 口径；server 整目录——deps/runtimeconfig/依赖 dll 全带，#51 产物物理齐全教训）──
New-Item -ItemType Directory -Force -Path $DeployRoot | Out-Null
Copy-Item $dllSrc -Destination $DeployRoot -Force
# server 整目录部署：开发布局=bin/Release/net8.0 全量；发布布局=server/ 目录全量
$serverDirSrc = if ($SourceDir -ne "" -and (Test-Path (Join-Path $SourceDir "server"))) {
    Join-Path $SourceDir "server"
} elseif ($serverSrc -match "^(.+)\\CadMcp\.Server\.dll$") {
    $Matches[1]   # 开发布局——server publish 输出目录
} else { $null }
if ($serverDirSrc -and (Test-Path $serverDirSrc)) {
    Copy-Item (Join-Path $serverDirSrc "*") -Destination $DeployRoot -Force
    $depCount = (Get-ChildItem $DeployRoot -File).Count
    if (-not (Test-Path (Join-Path $DeployRoot "CadMcp.Server.runtimeconfig.json"))) {
        throw "部署不完整：runtimeconfig.json 缺失（server 目录源不对——#51 产物物理齐全检查）"
    }
    Write-Host "② 部署完成: $DeployRoot（$depCount 文件——server 整目录含运行时依赖）"
} else {
    throw "server 目录定位失败（#51 缺件拒绝）——SourceDir=$SourceDir serverSrc=$serverSrc"
}
$deployedDll = Join-Path $DeployRoot "$Shell.dll"

# ── ④ 注册表键写入（版本腿映射）──
# gcad23→R23 / gcad2425→R24+R25 双腿 / gcad26→R26（zh-CN\Applications——真机 2026-12-03 口径）
$legs = switch ($Shell) {
    "gcad23"   { @("R23") }
    "gcad2425" { @("R24", "R25") }
    "gcad26"   { @("R26") }
}
$desc = "cad-mcp-for-gstarsoft AI bridge ($($Shell.Substring(4)))"
foreach ($leg in $legs) {
    $keyPath = "$Root\$leg\zh-CN\Applications\$AppKey"
    New-Item -Path $keyPath -Force | Out-Null
    New-ItemProperty -Path $keyPath -Name "LOADER" -Value $deployedDll -PropertyType String -Force | Out-Null
    New-ItemProperty -Path $keyPath -Name "MANAGED" -Value 1 -PropertyType DWord -Force | Out-Null
    New-ItemProperty -Path $keyPath -Name "DESCRIPTION" -Value $desc -PropertyType String -Force | Out-Null
    Write-Host "③ 键写入: $keyPath → LOADER=$deployedDll MANAGED=1"
}

# ── ⑤ 四宿主接线（§4.1 #5——同一 server 名下的第二套连接器；JSONC 编辑）──
$serverExeDeployed = Join-Path $DeployRoot "CadMcp.Server.exe"
Write-Host ""
Write-Host "=== 四宿主接线（手动项——各宿主 MCP 配置注入以下命令）==="
Write-Host "server 命令: $serverExeDeployed --transport stdio"
Write-Host "  WorkBuddy  : 设置 → 连接器 → 自定义 MCP → command=$serverExeDeployed args=['--transport','stdio']"
Write-Host "  豆包/Trae  : mcp.json → cad-mcp-for-gstarsoft 条目同上"
Write-Host "  千问办公   : 连接器配置同上"
Write-Host "（㉕ 排查步会逐宿主核 tools/list——此处只输出接线参数）"

Write-Host ""
Write-Host "=== 安装完成 ==="
Write-Host "验证：启动浩辰 → boot-gcad.log 六步再现 → discovery 文件生成"
Write-Host "卸载：powershell -File uninstall-gstarsoft.ps1 [-Shell $Shell]"
