# cad-mcp-for-gstarsoft 卸载器 · 序22 ㉑（两级卸载——删键+部署清理，配置备份保留）
# 用法：powershell -ExecutionPolicy Bypass -File uninstall-gstarsoft.ps1 [-Shell gcad26] [-KeepDeploy]
param(
    [ValidateSet("gcad23", "gcad2425", "gcad26", "all")]
    [string]$Shell = "all",
    [switch]$KeepDeploy   # 保留部署目录（仅删键）
)

$ErrorActionPreference = "Stop"
$Root = "HKCU:\Software\Gstarsoft\GstarCAD"
$DeployRoot = Join-Path $env:LOCALAPPDATA "cad-mcp-gstarsoft\deploy"
$AppKey = "cad-mcp-gstarsoft"

$gcad = Get-Process gcad -ErrorAction SilentlyContinue
if ($gcad) { Write-Warning "GStarCAD 运行中 (pid=$($gcad.Id))——卸载后需重启浩辰生效" }

$legs = switch ($Shell) {
    "gcad23"   { @("R23") }
    "gcad2425" { @("R24", "R25") }
    "gcad26"   { @("R26") }
    "all"      { @("R23", "R24", "R25", "R26") }
}

foreach ($leg in $legs) {
    $keyPath = "$Root\$leg\zh-CN\Applications\$AppKey"
    if (Test-Path $keyPath) {
        Remove-Item $keyPath -Force
        Write-Host "键已删: $keyPath"
    } else {
        Write-Host "键不存在（跳过）: $keyPath"
    }
}

if (-not $KeepDeploy) {
    if (Test-Path $DeployRoot) {
        # 配置备份保留纪律：只删部署目录，%LOCALAPPDATA%\cad-mcp-gstarsoft 下其他（discovery/log/宿主配置）不动
        Remove-Item $DeployRoot -Recurse -Force
        Write-Host "部署目录已删: $DeployRoot"
    }
} else {
    Write-Host "部署目录保留（-KeepDeploy）: $DeployRoot"
}

Write-Host "=== 卸载完成（宿主连接器配置未动——用户手动清理各自 mcp.json 条目）==="
