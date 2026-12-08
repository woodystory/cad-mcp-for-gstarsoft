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
# B-14（2026-12-06）：壳专属部署目录——net48/net8 的 System.Text.Json 同名不同版本，
# 三壳共用 deploy\ 根会互相覆盖（net8 版 676,648 字节盖掉 net48 版 644,888）→ 浩辰 24/25 启动即崩。
$ShellDeployDir = Join-Path $DeployRoot $Shell
$AppKey = "cad-mcp-gstarsoft"

Write-Host "=== cad-mcp-for-gstarsoft installer (shell=$Shell) ==="

# ── ① 浩辰进程检测（DLL 锁定防护）──
$gcad = Get-Process gcad -ErrorAction SilentlyContinue
if ($gcad) {
    Write-Warning "GStarCAD 正在运行 (pid=$($gcad.Id))——部署文件可能被锁定；建议先关闭浩辰再安装"
}

# ── ② 源定位 ──
if ($SourceDir -eq "") {
    # 开发布局默认（三壳 TFM：gcad23/gcad2425 = net48，gcad26 = net8.0-windows）
    $repoRoot = Split-Path -Parent $PSScriptRoot
    $shellOutDir = if ($Shell -eq "gcad26") { Join-Path $repoRoot "shells\$Shell\bin\Release\net8.0-windows" }
                   else { Join-Path $repoRoot "shells\$Shell\bin\Release\net48" }
    $serverDirSrc = Join-Path $repoRoot "src\CadMcp.Server\bin\Release\net8.0"
} else {
    # 发布 zip 布局：v2 每壳独立目录 shells\<shell>\；v1 遗留平铺 shells\ 作兜底
    $v2 = Join-Path $SourceDir "shells\$Shell"
    $shellOutDir = if (Test-Path (Join-Path $v2 "$Shell.dll")) { $v2 } else { Join-Path $SourceDir "shells" }
    $serverDirSrc = Join-Path $SourceDir "server"
}
$dllSrc = Join-Path $shellOutDir "$Shell.dll"
$serverSrc = Join-Path $serverDirSrc "CadMcp.Server.dll"
$serverExe = Join-Path $serverDirSrc "CadMcp.Server.exe"
foreach ($f in @($dllSrc, $serverSrc)) {
    if (-not (Test-Path $f)) { throw "源文件缺失: $f（#51 教训——缺件必须显式报错，不得静默）" }
}
Write-Host "① 源就绪: $dllSrc"

# ── ③ 部署（隔离目录——§7.1.2④ 口径）──
# B-13（2026-12-05 P-05b 真机抓出）：net48 壳（gcad23/gcad2425）依赖 9 个 NuGet DLL
# （System.Text.Json / Encodings.Web / Memory / Buffers / Numerics.Vectors /
#   Runtime.CompilerServices.Unsafe / Threading.Tasks.Extensions / ValueTuple / Bcl.AsyncInterfaces）。
# 只拷壳 dll → CAD 侧 Assembly.LoadFrom 抛 FileNotFoundException → autoload 静默失败 → 桥不进进程。
# B-14（2026-12-06）：壳进「专属目录」deploy\<shell>\；server 进 deploy\server\。
# 三层依赖（net48 壳依赖 / net8 壳依赖 / net8 server 依赖）各占一目录，杜绝同名版本互盖。
New-Item -ItemType Directory -Force -Path $ShellDeployDir | Out-Null
Get-ChildItem (Join-Path $shellOutDir "*.dll") |
    Where-Object { $_.BaseName -eq $Shell -or $_.BaseName -notin @("gcad23", "gcad2425", "gcad26") } |
    Copy-Item -Destination $ShellDeployDir -Force
$serverDst = Join-Path $DeployRoot "server"
New-Item -ItemType Directory -Force -Path $serverDst | Out-Null
Copy-Item (Join-Path $serverDirSrc "*") -Destination $serverDst -Force
$depCount = (Get-ChildItem $ShellDeployDir -File).Count
if (-not (Test-Path (Join-Path $serverDst "CadMcp.Server.runtimeconfig.json"))) {
    throw "部署不完整：runtimeconfig.json 缺失（server 目录源不对——#51 产物物理齐全检查）"
}
# B-14：net48 壳依赖完整性硬校验（缺 System.Text.Json 则该壳必装通失败，宁可报错不静默）
if ($Shell -ne "gcad26" -and -not (Test-Path (Join-Path $ShellDeployDir "System.Text.Json.dll"))) {
    throw "部署不完整：$ShellDeployDir 缺 net48 依赖 System.Text.Json.dll（源目录不是依赖齐全的那份）"
}
Write-Host "② 部署完成: $ShellDeployDir（壳层 $depCount 文件含依赖）+ $serverDst"
$deployedDll = Join-Path $ShellDeployDir "$Shell.dll"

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
$serverExeDeployed = Join-Path $serverDst "CadMcp.Server.exe"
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
