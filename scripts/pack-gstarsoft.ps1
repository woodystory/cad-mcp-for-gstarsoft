# cad-mcp-for-gstarsoft 打包脚本 · 序25 ㉔（SDP §7.1.6）
# build → 收集 → 载荷断言（三壳缺一拒打包——#51 教训）→ zip
# 用法：powershell -ExecutionPolicy Bypass -File pack-gstarsoft.ps1 [-OutDir dist] [-SkipBuild]
param(
    [string]$OutDir = "dist",
    [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"
$root = if ($PSScriptRoot) { Split-Path $PSScriptRoot -Parent } else { "." }
Set-Location $root   # publish 相对路径锚定仓库根（子进程 cwd 继承自调用方——不锚定会 MSB1009）
# 发布面包名自描述（acad 口径：cad-mcp-for-autocad-v{ver}-{stamp}-win-x64.zip）——
# 包名即版本证词：下载页/校验记录/截图里包名直接回答"这是哪个版本"。
# 改版本号或重打包时同步改这两处（#13 冻结闸门：server.json/manifest/connector-meta 三戳联动同一天改）。
$PkgVersion = "1.0.0"
$PkgStamp = "20261208b"
$staging = Join-Path $OutDir "cad-mcp-for-gstarsoft"
$shells = @("gcad23", "gcad2425", "gcad26")

if (-not $SkipBuild) {
    # 浩辰进程守卫：DLL 被锁 publish 必败（MSB3027）——硬停要求关闭（构建动作需独占 bin）
    $gcad = Get-Process gcad -ErrorAction SilentlyContinue
    if ($gcad) { throw "GStarCAD 运行中 (pid=$($gcad.Id))——请先关闭浩辰再打包（bin 目录 DLL 被锁）" }
    Write-Host "=== 1. clean+publish（三壳 + server）==="
    # 清空 staging：旧布局（shells/ 根下平铺三壳）的残留文件不得混进新包
    if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
    # B-14（2026-12-06）：每壳独立 staging 子目录 shells/<shell>/。
    # 原实现三壳 publish 到同一个 shells/ → net8 版 System.Text.Json.dll（676,648）覆盖
    # net48 版（644,888）→ 浩辰 24/25 一启动即崩、23 报托管异常、26 正常。
    # 依赖同名不同版本的程序集不得共处一室——包内布局是这条约束的第一道闸。
    foreach ($s in $shells) {
        dotnet publish "shells/$s/$s.csproj" -c Release -o "$staging/shells/$s" | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "publish $s 失败" }
    }
    dotnet publish "src/CadMcp.Server/CadMcp.Server.csproj" -c Release -o "$staging/server" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "publish server 失败" }
} else {
    Write-Host "=== SkipBuild：跳过构建，只做断言与打包 ==="
}

# B-13（2026-12-05 P-05b 真机抓出）：net48 壳（gcad23/gcad2425）依赖 9 个 NuGet DLL——
# publish 输出偶有缺件。兜底：构建后从各自 net48 输出目录显式同步整组依赖（B-14：各归各目录）。
foreach ($s in @("gcad23", "gcad2425")) {
    $net48Out = "shells/$s/bin/Release/net48"
    if (-not $SkipBuild -and (Test-Path $net48Out)) {
        Copy-Item "$net48Out/*.dll" -Destination "$staging/shells/$s" -Force
    }
}

Write-Host "=== 2. 载荷断言（三壳缺一拒打包——#51 教训）==="
$missing = @()
foreach ($s in $shells) {
    if (-not (Test-Path "$staging/shells/$s/$s.dll")) { $missing += "shells/$s/$s.dll" }
}
foreach ($f in @("CadMcp.Server.dll", "CadMcp.Server.exe")) {
    if (-not (Test-Path "$staging/server/$f")) { $missing += "server/$f" }
}
# B-13：net48 壳依赖断言（缺一即拒——依赖不全 = 2023/2024/2025 装通必静默失败）
$requiredNet48Deps = @(
    "System.Text.Json.dll", "System.Text.Encodings.Web.dll", "System.Memory.dll",
    "System.Buffers.dll", "System.Numerics.Vectors.dll",
    "System.Runtime.CompilerServices.Unsafe.dll", "System.Threading.Tasks.Extensions.dll",
    "System.ValueTuple.dll", "Microsoft.Bcl.AsyncInterfaces.dll"
)
foreach ($s in @("gcad23", "gcad2425")) {
    foreach ($f in $requiredNet48Deps) {
        if (-not (Test-Path "$staging/shells/$s/$f")) { $missing += "shells/$s/$f (net48 dep)" }
    }
}
# 注：gcad 壳=单文件合并（Bridge/Shared 源码内联进壳 dll——壳 csproj Compile Include）——无独立 Bridge.dll 断言项（acad bundle 布局差异点）
if ($missing.Count -gt 0) {
    throw "缺件拒绝：$($missing -join ', ') —— 打包中止（#51：验收入口=包内产物物理齐全）"
}
Write-Host "载荷齐备：三壳 $($shells.Count)×独立目录 + server + net48 依赖 ✓"

# B-14 回归守卫：跨壳同名 DLL 必须被目录隔离（同一 staging 目录内出现两个版本 = 布局回退，立即拒）
$flatCount = (Get-ChildItem "$staging/shells" -File -ErrorAction SilentlyContinue).Count
if ($flatCount -gt 0) {
    throw "布局回退：$staging/shells 根下仍有 $flatCount 个散落文件——三壳必须各自成目录（B-14）"
}

Write-Host "=== 3. 附分发层文件（对齐 acad 包顶层——2026-12-06）==="
Copy-Item "$root/installer/install-gstarsoft.ps1" -Destination $staging -Force
Copy-Item "$root/installer/uninstall-gstarsoft.ps1" -Destination $staging -Force
if (Test-Path "$root/server.json") { Copy-Item "$root/server.json" -Destination $staging -Force }

# 引导性简介（缺这套的后果实测：用户说「检查浩辰CAD连接状态」时模型匹配不到，改去查进程/COM）
# acad 包顶层 9 文件的等价物——分发层不是装饰：SKILL 决定模型「会不会用」，connector-meta 决定
# 宿主卡片「显不显示」，manifest 决定升级校验，TRADEMARK/LICENSE 决定能不能合规分发。
$distFiles = @(
    "connector-meta.json", "mcp.json", "manifest.json", "TRADEMARK-NOTES.md",
    "LICENSE", "icon.png", "README.md", "README.zh-CN.md",
    "MANUAL-INSTALL.md", "MANUAL-INSTALL.zh-CN.md"
)
foreach ($f in $distFiles) {
    if (-not (Test-Path "$root/$f")) { throw "分发层缺件：$f 不存在于仓库根——补文件后再打包" }
    Copy-Item "$root/$f" -Destination $staging -Force
}
# 安装截图随包分发（MANUAL-INSTALL 嵌图引用——离线可读；acad 同口径 figures/install/ 19 张）
$figSrc = "$root/docs/figures/install"
$figDst = Join-Path $staging "figures/install"
New-Item -ItemType Directory -Force -Path $figDst | Out-Null
$figCount = 0
if (Test-Path $figSrc) {
    foreach ($f in (Get-ChildItem "$figSrc/*.png")) {
        Copy-Item $f.FullName -Destination $figDst -Force
        $figCount++
    }
}
if ($figCount -lt 20) { throw "figures 缺件：仅 $figCount 张 png（预期 24 张四宿主截图）——补齐后再打包" }
Write-Host "figures/install: $figCount png 随包"
# SKILL 双位置（acad 口径：包顶层 SKILL.md 供人看/宿主扫描；skills/<name>/SKILL.md 供技能装载器识别）
$skillSrc = "$root/skills/cad-mcp-for-gstarsoft/SKILL.md"
if (-not (Test-Path $skillSrc)) { throw "分发层缺件：skills/cad-mcp-for-gstarsoft/SKILL.md" }
Copy-Item $skillSrc -Destination "$staging/SKILL.md" -Force
$skillDst = Join-Path $staging "skills/cad-mcp-for-gstarsoft"
New-Item -ItemType Directory -Force -Path $skillDst | Out-Null
Copy-Item $skillSrc -Destination $skillDst -Force
Write-Host "分发层就位：$($distFiles.Count) 文件 + SKILL.md（双位置）"

Write-Host "=== 4. zip 打包 ==="
$zipPath = Join-Path $OutDir ("cad-mcp-for-gstarsoft-v{0}-{1}-win-x64.zip" -f $PkgVersion, $PkgStamp)
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
Compress-Archive -Path "$staging/*" -DestinationPath $zipPath -Force
$zipInfo = Get-Item $zipPath
$hash = (Get-FileHash $zipPath -Algorithm SHA256).Hash
Write-Host "打包完成: $zipPath ($([math]::Round($zipInfo.Length/1MB, 2)) MB)"
Write-Host "sha256: $hash"
# .sha256 旁文件（acad 同口径——manifest.json 的 note 承诺「对照 .sha256 校验」）
Set-Content -Path "$zipPath.sha256" -Value ("{0}  {1}" -f $hash, (Split-Path $zipPath -Leaf)) -Encoding ASCII -NoNewline
