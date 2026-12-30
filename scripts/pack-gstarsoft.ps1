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
# 本地真机测试包（Track 1.2 C1~C5 走查用）：1.1.0-test/20261219——不与已烧号 v1.0.0 混淆，测完即弃。
# 正式发版仍走 Track 3.3（届时恢复正式戳）。发布即烧号纪律：测试戳永不 publish。
$PkgVersion = "1.1.0"
$PkgStamp = "20261230"
$BuildId = "b8495501"        # 与 CadMcp.Shared/Provenance.cs 的 BuildTag 常量保持一致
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
# 分发层文件映射（键 = 包内文件名，值 = 仓库内真源路径）。
# 2026-12-08 二级目录重排后用户文档真源移到 docs/<lang>/，本表随真源更新——重组前脚本仍按仓库根取件，
# 在"分发层缺件"处硬拒打包（本次重打包实测抓出；acad 侧 pack_release.py 用 docs_need 映射表同一口径）。
$distFiles = @{
    "connector-meta.json"     = "connector-meta.json"
    "mcp.json"                = "mcp.json"
    "manifest.json"           = "manifest.json"
    "TRADEMARK-NOTES.md"      = "docs/en/TRADEMARK-NOTES.md"
    "LICENSE"                 = "LICENSE"
    "icon.png"                = "icon.png"
    "README.md"               = "README.md"
    "README.zh-CN.md"         = "README.zh-CN.md"
    "MANUAL-INSTALL.md"       = "docs/en/MANUAL-INSTALL.md"
    "MANUAL-INSTALL.zh-CN.md" = "docs/zh-CN/MANUAL-INSTALL.md"
}
foreach ($dst in $distFiles.Keys) {
    $src = $distFiles[$dst]
    if (-not (Test-Path "$root/$src")) { throw "分发层缺件：$src 不存在——补文件后再打包" }
    Copy-Item "$root/$src" -Destination (Join-Path $staging $dst) -Force
}

# 链接重写：zip 内没有 docs/ 层，仓库版相对链接进包即 404（acad pack_release.py 同规则）
#   ① docs/<lang>/MANUAL-INSTALL.md → 包内根级文件名（MANUAL-INSTALL[.zh-CN].md）
#   ② 其余 docs/<lang>/X → GitHub 绝对 URL（ARCHITECTURE/TESTING/TRADEMARK-NOTES 不进包）
#   ③ ../figures/install/ → figures/install/（MANUAL 从 docs/<lang>/ 扁平到根后，父级引用失效）
#   ④ docs/figures/demo/ → figures/demo/（12-15 README 加 demo GIF 后首次打包——49b88a3 引入，
#      原 ③ 规则不覆盖 demo 路径，守卫 ](docs/ 拦截；修法与 install 截图同构=拷进包+重写）
$ghRepo = "https://github.com/woodystory/cad-mcp-for-gstarsoft"
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
foreach ($f in @("README.md", "README.zh-CN.md", "MANUAL-INSTALL.md", "MANUAL-INSTALL.zh-CN.md")) {
    $p = Join-Path $staging $f
    $t = [System.IO.File]::ReadAllText($p, [System.Text.Encoding]::UTF8)
    $t = $t.Replace("docs/zh-CN/MANUAL-INSTALL.md", "MANUAL-INSTALL.zh-CN.md")
    $t = $t.Replace("docs/en/MANUAL-INSTALL.md", "MANUAL-INSTALL.md")
    $t = $t.Replace("docs/zh-CN/", "$ghRepo/blob/main/docs/zh-CN/")
    $t = $t.Replace("docs/en/", "$ghRepo/blob/main/docs/en/")
    $t = $t.Replace("../../releases", "$ghRepo/releases")
    $t = $t.Replace("../figures/install/", "figures/install/")
    $t = $t.Replace("docs/figures/demo/", "figures/demo/")
    if ($t -match '\.\./figures/') { throw "链接重写失败：$f 仍含 ../figures/ 引用（包内会 404）" }
    if ($t -match '\]\(docs/') { throw "链接重写失败：$f 仍含相对 docs/ 链接（包内无 docs 层）" }
    [System.IO.File]::WriteAllText($p, $t, $utf8NoBom)
}

# 三戳联动断言（#13 闸门）：manifest / connector-meta / server.json 的版本必须同 PkgVersion；
# manifest.build 必须等于本次 PkgStamp（原实现只拷不写，旧包 manifest.build 停在 20261206，与包名戳不符）
# 2026-12-19 扩展：server.json/connector-meta.json 从"只校验"改"先改写再校验"——测试戳（1.1.0-test）
# 与真源固定版本（1.0.0）不同，不改写则断言必红；发布正式版时同样成立（真源永远滞后于新戳）。
$mfPath = Join-Path $staging "manifest.json"
$mf = [System.IO.File]::ReadAllText($mfPath, [System.Text.Encoding]::UTF8)
$mf = [regex]::Replace($mf, '"version"\s*:\s*"[^"]+"', ('"version": "{0}"' -f $PkgVersion))
$mf = [regex]::Replace($mf, '"build"\s*:\s*"[^"]+"', ('"build": "{0}"' -f $PkgStamp))
[System.IO.File]::WriteAllText($mfPath, $mf, $utf8NoBom)
foreach ($jf in @("manifest.json", "connector-meta.json", "server.json")) {
    $jp = Join-Path $staging $jf
    if (-not (Test-Path $jp)) { continue }
    $obj = [System.IO.File]::ReadAllText($jp, [System.Text.Encoding]::UTF8)
    $obj = [regex]::Replace($obj, '"version"\s*:\s*"[^"]+"', ('"version": "{0}"' -f $PkgVersion))
    [System.IO.File]::WriteAllText($jp, $obj, $utf8NoBom)
    $chk = [System.IO.File]::ReadAllText($jp, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
    if ($chk.version -ne $PkgVersion) { throw "版本戳不一致：$jf version=$($chk.version) ≠ $PkgVersion" }
}
$mfObj = [System.IO.File]::ReadAllText($mfPath, [System.Text.Encoding]::UTF8) | ConvertFrom-Json
if ($mfObj.build -ne $PkgStamp) { throw "manifest.build=$($mfObj.build) ≠ PkgStamp=$PkgStamp" }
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
# README demo GIF 随包分发（12-15 49b88a3 引入——链接重写后指向 figures/demo/，缺件=README 破图）
$demoSrc = "$root/docs/figures/demo"
if (Test-Path $demoSrc) {
    $demoDst = Join-Path $staging "figures/demo"
    New-Item -ItemType Directory -Force -Path $demoDst | Out-Null
    Get-ChildItem "$demoSrc/*.gif" | Copy-Item -Destination $demoDst -Force
    Write-Host "figures/demo: $((Get-ChildItem "$demoDst/*.gif").Count) gif 随包"
}
# SKILL 双位置（acad 口径：包顶层 SKILL.md 供人看/宿主扫描；skills/<name>/SKILL.md 供技能装载器识别）
$skillSrc = "$root/skills/cad-mcp-for-gstarsoft/SKILL.md"
if (-not (Test-Path $skillSrc)) { throw "分发层缺件：skills/cad-mcp-for-gstarsoft/SKILL.md" }
Copy-Item $skillSrc -Destination "$staging/SKILL.md" -Force
# 连接器 SKILL 行数闸（acad D4 同构，v1.1.0 补齐 1.3 遗留）：>200 行=触发词稀释风险，打包即拒
$skillLines = (Get-Content $skillSrc | Measure-Object -Line).Lines
if ($skillLines -gt 200) { throw "SKILL.md $skillLines 行 >200 闸——先裁剪再打包（1.3 遗留收口）" }
Write-Host "连接器 SKILL.md: $skillLines 行（≤200 闸通过）"
$skillDst = Join-Path $staging "skills/cad-mcp-for-gstarsoft"
New-Item -ItemType Directory -Force -Path $skillDst | Out-Null
Copy-Item $skillSrc -Destination $skillDst -Force
# 预置技能清单（v1.1.0，12-30 定案）：三 skill 整目录随包分发——SKILL.md+scripts/ 同入，
# 安装即用（用户原话："必须预置审图+编码重命名+元skill，保证用户安装即用"）。
# 口径：cadx-drawing-audit（审图）/ cadx-tag-renumber（编号重编 v0.1.0，规则 6 不进预置区）/ cadx-skill-smith（元 skill v0.1.0）。
$presetSkills = @("cadx-drawing-audit", "cadx-tag-renumber", "cadx-skill-smith")
foreach ($ps in $presetSkills) {
    $psSrc = "$root/skills/$ps"
    if (-not (Test-Path "$psSrc/SKILL.md")) { throw "分发层缺件：skills/$ps/SKILL.md（预置技能清单未入位）" }
    $psDst = Join-Path $staging "skills/$ps"
    New-Item -ItemType Directory -Force -Path $psDst | Out-Null
    Copy-Item "$psSrc/*" -Destination $psDst -Recurse -Force
    $n = (Get-ChildItem $psDst -Recurse -File).Count
    Write-Host "预置技能: $ps（$n 文件）"
}
Write-Host "分发层就位：$($distFiles.Count) 文件 + SKILL.md（双位置）+ 预置技能 $($presetSkills.Count) 件"

Write-Host "=== 4. zip 打包 ==="
# build provenance 终验：server dll 元数据 blob 须含 BuildTag（AssemblyMetadata，UTF-8）
$srvDll = Join-Path $staging "server/CadMcp.Server.dll"
if (-not (Test-Path $srvDll)) { throw "server/CadMcp.Server.dll 缺件（staging 布局异常）" }
$btBytes = [System.Text.Encoding]::UTF8.GetBytes("$BuildId")
$dllBytes = [System.IO.File]::ReadAllBytes($srvDll)
$found = $false
for ($i = 0; $i -le $dllBytes.Length - $btBytes.Length; $i++) {
    if ($dllBytes[$i] -eq $btBytes[0]) {
        $match = $true
        for ($j = 1; $j -lt $btBytes.Length; $j++) { if ($dllBytes[$i+$j] -ne $btBytes[$j]) { $match = $false; break } }
        if ($match) { $found = $true; break }
    }
}
if (-not $found) { throw "终验失败: server dll 缺 AssemblyMetadata BuildTag $BuildId（staging dll 与当前源码不同步？）" }
Write-Host "build provenance: $BuildId 在位（server dll 元数据 blob）"
# zip 产名=固定名（12-30 woody 拍板两仓统一：与 acad 的 cad-mcp-for-autocad-win-x64.zip 同形态；
# 12-12 定案原义=发布资产固定名+升级覆盖解压零改配置。带戳留档由发布流程复制到 dist/archive）
$zipPath = Join-Path $OutDir "cad-mcp-for-gstarsoft-win-x64.zip"
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
# v1.1.0 起长期形态（12-30 15:07 woody 终裁）：zip 内套顶级文件夹 cad-mcp-for-gstarsoft-win-x64/——
# 大部分用户不用默认解压（7-Zip"解压到当前位置"/Expand-Archive 会撒一地）。此形态替代 11-28 平铺定案。
# 代价自洽：MANUAL-INSTALL "<解压目录>\server\..." 语义不变（用户把顶级文件夹当解压目录即可）；
# mcp.json 相对路径不变（cwd=顶级文件夹）；install -SourceDir 传顶级文件夹路径。
$topFolder = "cad-mcp-for-gstarsoft-win-x64"
$tempZipRoot = Join-Path $OutDir "_zip-stage"
if (Test-Path $tempZipRoot) { Remove-Item $tempZipRoot -Recurse -Force }
New-Item -ItemType Directory -Force -Path (Join-Path $tempZipRoot $topFolder) | Out-Null
Copy-Item "$staging/*" (Join-Path $tempZipRoot $topFolder) -Recurse -Force
Compress-Archive -Path "$tempZipRoot/$topFolder" -DestinationPath $zipPath -Force
Remove-Item $tempZipRoot -Recurse -Force
$zipInfo = Get-Item $zipPath
$hash = (Get-FileHash $zipPath -Algorithm SHA256).Hash
Write-Host "打包完成: $zipPath ($([math]::Round($zipInfo.Length/1MB, 2)) MB)"
Write-Host "sha256: $hash"
# .sha256 旁文件（acad 同口径——manifest.json 的 note 承诺「对照 .sha256 校验」）
Set-Content -Path "$zipPath.sha256" -Value ("{0}  {1}" -f $hash, (Split-Path $zipPath -Leaf)) -Encoding ASCII -NoNewline
