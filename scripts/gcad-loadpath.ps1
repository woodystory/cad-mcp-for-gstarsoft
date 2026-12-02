# cad-mcp-for-gstarsoft 双路径加载正式化脚本（执行序 9 · §7.1.2⑤ 发现文件·加载）
# 依据：闸门期实测口径（2026-11-30 闸门A / 2026-12-01 闸门B 报告）
#   路径一 = netload 手动（开发期验证用——浩辰命令行 NETLOAD 或拖入）
#   路径二 = 注册表自启动（HKCU\SOFTWARE\Gstarsoft\GstarCAD\R2x\<lang>\Applications\<KeyName>）
#            键值 = LOADER(String, 壳 DLL 绝对路径) + MANAGED(DWORD 1, 必须显式——实测缺省不加载)
# 已排除路径（2026-11-30 实测登记）：浩辰 Startup 组机制（Profiles\...\Appload\Startup）实测致启动崩溃——本脚本永不写入
# 正式壳 DLL 支持矩阵：gcad23.dll(2023/R23) / gcad2425.dll(2024-2025/R24-R25) / gcad26.dll(2026/R26)

param(
    [Parameter(Mandatory = $true)][ValidateSet("2023", "2024", "2025", "2026")]
    [string]$GcadYear,                                   # 目标浩辰版本
    [Parameter(Mandatory = $true)][string]$LoaderPath,   # 壳 DLL 绝对路径
    [switch]$Remove                                      # 卸载模式（删键）
)

$ErrorActionPreference = "Stop"

# Rxx 版本键映射（闸门期实测：2026 = R26；2023/2024/2025 同构 R23/R24/R25——安装器㉑ 真机逐版核）
$revMap = @{ "2023" = "R23"; "2024" = "R24"; "2025" = "R25"; "2026" = "R26" }
$rev = $revMap[$GcadYear]

# 语言子键探测（闸门期 = zh-CN；en-US 同构——按存在键自动适配）
$baseKey = "HKCU:\SOFTWARE\Gstarsoft\GstarCAD\$rev"
$langKey = Get-ChildItem $baseKey -ErrorAction SilentlyContinue |
    Where-Object { $_.PSChildName -in @("zh-CN", "en-US") } |
    Select-Object -First 1
if ($null -eq $langKey) {
    Write-Error "未找到浩辰 $GcadYear 语言配置键（$baseKey 下无 zh-CN/en-US）——请确认浩辰 $GcadYear 已安装并至少启动过一次"
}
$appKey = Join-Path $langKey.PSPath "Applications\cad-mcp-gstarsoft"

if ($Remove) {
    if (Test-Path $appKey) {
        Remove-Item $appKey -Recurse -Force
        Write-Host "✓ 已卸载：$appKey"
    } else {
        Write-Host "（无残留键——已干净）"
    }
    exit 0
}

# 加载前校验：DLL 必须真实存在（#51 教训——缺件 LOADER 指向空路径 = 静默不加载）
if (-not (Test-Path $LoaderPath)) {
    Write-Error "LOADER 指向的 DLL 不存在: $LoaderPath（#51 教训——缺件必败）"
}
$expectedDll = @{ "2023" = "gcad23.dll"; "2024" = "gcad2425.dll"; "2025" = "gcad2425.dll"; "2026" = "gcad26.dll" }[$GcadYear]
if ((Split-Path $LoaderPath -Leaf) -ne $expectedDll) {
    Write-Error "DLL 与版本不匹配：$GcadYear 需要 $expectedDll，实际 $(Split-Path $LoaderPath -Leaf)"
}

# 写键（闸门期口径：LOADER + MANAGED=1；LOADCTRLS=2 同写——选型调研映射表口径）
New-Item -Path $appKey -Force | Out-Null
New-ItemProperty -Path $appKey -Name "LOADER" -Value $LoaderPath -PropertyType String -Force | Out-Null
New-ItemProperty -Path $appKey -Name "MANAGED" -Value 1 -PropertyType DWord -Force | Out-Null
New-ItemProperty -Path $appKey -Name "LOADCTRLS" -Value 2 -PropertyType DWord -Force | Out-Null
New-ItemProperty -Path $appKey -Name "DESCRIPTION" -Value "cad-mcp-for-gstarsoft AI bridge ($GcadYear)" -PropertyType String -Force | Out-Null

Write-Host "✓ 注册表自启动已配置："
Write-Host "  键    = $appKey"
Write-Host "  LOADER = $LoaderPath"
Write-Host "  MANAGED = 1 (DWORD)  LOADCTRLS = 2 (DWORD)"
Write-Host ""
Write-Host "验证步骤（两路径加载断言）："
Write-Host "  路径一（netload）：浩辰 $GcadYear 命令行输入 NETLOAD → 选择 $LoaderPath → 检查 %LOCALAPPDATA%\cad-mcp-diag\boot-gcad.log 出现 ①-⑤ 序列"
Write-Host "  路径二（自启动）：重启浩辰 $GcadYear → 同上检查 boot-gcad.log + 任务管理器模块表含 $(Split-Path $LoaderPath -Leaf)"
