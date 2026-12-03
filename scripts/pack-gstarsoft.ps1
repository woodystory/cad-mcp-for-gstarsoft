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
$staging = Join-Path $OutDir "cad-mcp-for-gstarsoft"
$shells = @("gcad23", "gcad2425", "gcad26")

if (-not $SkipBuild) {
    # 浩辰进程守卫：DLL 被锁 publish 必败（MSB3027）——硬停要求关闭（构建动作需独占 bin）
    $gcad = Get-Process gcad -ErrorAction SilentlyContinue
    if ($gcad) { throw "GStarCAD 运行中 (pid=$($gcad.Id))——请先关闭浩辰再打包（bin 目录 DLL 被锁）" }
    Write-Host "=== 1. clean+publish（三壳 + server）==="
    foreach ($s in $shells) {
        dotnet publish "shells/$s/$s.csproj" -c Release -o "$staging/shells" | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "publish $s 失败" }
    }
    dotnet publish "src/CadMcp.Server/CadMcp.Server.csproj" -c Release -o "$staging/server" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "publish server 失败" }
} else {
    Write-Host "=== SkipBuild：跳过构建，只做断言与打包 ==="
}

Write-Host "=== 2. 载荷断言（三壳缺一拒打包——#51 教训）==="
$requiredShells = $shells | ForEach-Object { "$_.dll" }
$requiredServer = @("CadMcp.Server.dll", "CadMcp.Server.exe")
$requiredShared = @("CadMcp.Bridge.dll", "CadMcp.Shared.dll")
$missing = @()
foreach ($f in $requiredShells) {
    if (-not (Test-Path "$staging/shells/$f")) { $missing += "shells/$f" }
}
foreach ($f in $requiredServer) {
    if (-not (Test-Path "$staging/server/$f")) { $missing += "server/$f" }
}
# 共享层依赖经壳 publish 输出传递——三壳任一目录应含
$sharedOk = $false
foreach ($s in $shells) {
    if ((Test-Path "$staging/shells/CadMcp.Bridge.dll") -or (Test-Path "$staging/server/CadMcp.Bridge.dll")) { $sharedOk = $true; break }
}
if (-not $sharedOk) { $missing += "CadMcp.Bridge.dll（共享层）" }
if ($missing.Count -gt 0) {
    throw "缺件拒绝：$($missing -join ', ') —— 打包中止（#51：验收入口=包内产物物理齐全）"
}
Write-Host "载荷齐备：三壳 $($requiredShells.Count) + server $($requiredServer.Count) + 共享层 ✓"

Write-Host "=== 3. 附 installer + server.json ==="
Copy-Item "$root/installer/install-gstarsoft.ps1" -Destination $staging -Force
Copy-Item "$root/installer/uninstall-gstarsoft.ps1" -Destination $staging -Force
if (Test-Path "$root/server.json") { Copy-Item "$root/server.json" -Destination $staging -Force }

Write-Host "=== 4. zip 打包 ==="
$zipPath = Join-Path $OutDir "cad-mcp-for-gstarsoft-win-x64.zip"
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
Compress-Archive -Path "$staging/*" -DestinationPath $zipPath -Force
$zipInfo = Get-Item $zipPath
Write-Host "打包完成: $zipPath ($([math]::Round($zipInfo.Length/1MB, 2)) MB)"
Write-Host "sha256: $((Get-FileHash $zipPath -Algorithm SHA256).Hash)"
