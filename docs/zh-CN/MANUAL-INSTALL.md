# 安装指南（MANUAL-INSTALL）

> 支持四种 MCP 宿主：**WorkBuddy / 豆包工作 / 千问办公 / Trae**。
> 四者均以**本地 stdio MCP server** 方式接入——无审核、无市场流程，每种约两分钟。
> 全程无需代码：下载解压 → 宿主里粘一段配置 → 启动浩辰，即可对话操作 CAD。
> **直接跳到你用的宿主章节**——每章都是完整流程，从解压到开始使用一页读完。
> 适用浩辰 **2023 / 2024 / 2025 / 2026**（可多版本并存）· v1.0.0 · 英文版：[docs/en/MANUAL-INSTALL.md](../en/MANUAL-INSTALL.md)
> **环境要求**：**.NET 8 运行时**（server 端依赖；`Runtime 8.0+`，已装桌面运行时或 SDK 同样满足）。自查 `dotnet --list-runtimes`，缺则到 dotnet.microsoft.com 免费下载。
> 缺它时 server 进程根本起不来，现象是「连接器连不上、浩辰里毫无动静」——排查见 [§5.1](#51-唯一权威日志)。

## 快速导航

| 你用的宿主 | 去哪一章 |
|---|---|
| WorkBuddy | [§1](#1-workbuddy) |
| 豆包工作 | [§2](#2-豆包工作) |
| 千问办公 | [§3](#3-千问办公) |
| Trae | [§4](#4-trae) |

## 0. 下载与解压（所有宿主通用，1 分钟）

### 下载

| 来源 | 下载地址 | 使用场景 |
|---|---|---|
| **GitHub Releases**（主） | https://github.com/woodystory/cad-mcp-for-gstarsoft/releases/tag/v1.0.0 | 直连可用时优先，先看 Release 页 |
| **GitHub 直链**（zip） | https://github.com/woodystory/cad-mcp-for-gstarsoft/releases/download/v1.0.0/cad-mcp-for-gstarsoft-win-x64.zip | 不想翻页，点开即下 |
| **GitHub + 加速前缀** | https://gh-proxy.com/https://github.com/woodystory/cad-mcp-for-gstarsoft/releases/download/v1.0.0/cad-mcp-for-gstarsoft-win-x64.zip | 直连卡顿或超时时换这条 |
| **Gitee 镜像** | https://gitee.com/woodystory/cad-mcp-for-gstarsoft/releases/download/v1.0.0/cad-mcp-for-gstarsoft-win-x64.zip | 国内直连优先，速度通常更快 |

下载文件名固定为 `cad-mcp-for-gstarsoft-win-x64.zip`；换版本时把地址里的 `v1.0.0` 替换掉即可。校验文件也可直取：在上面任意 `.zip` 地址末尾补 `.sha256`。

每个 Release 附 `.sha256` sidecar，可校验完整性：

```powershell
Get-FileHash .\cad-mcp-for-gstarsoft-win-x64.zip -Algorithm SHA256
# 与 .sha256 文件内容比对
```

### 解压

解压到**无空格路径**（如 `E:\cad-mcp-for-gstarsoft-win-x64\`）。解压后目录内容如下图：

![安装包解压](../figures/install/workbuddy-01-install-安装包解压.png)

```
server\                 CadMcp.Server.exe + 依赖（.NET 8）
shells\gcad23\          2023 壳 + net48 依赖（仅 11 个文件）
shells\gcad2425\        2024/2025 壳 + net48 依赖（一壳服务两个版本）
shells\gcad26\          2026 壳（net8，无额外依赖）
install-gstarsoft.ps1   uninstall-gstarsoft.ps1   ← 手动排障脚本（可选，见 §6）
SKILL.md  README.md  README.zh-CN.md  MANUAL-INSTALL*.md
connector-meta.json  mcp.json  manifest.json  server.json
TRADEMARK-NOTES.md  LICENSE  icon.png  skills\
```

**记住 server 路径**（后面配置要填的就是它）：`<解压目录>\server\CadMcp.Server.exe`

> 浩辰 2024 与 2025 共用一个壳 `gcad2425`——无需选择，装桥时自动写 `R24` 与 `R25` 两条注册表键。
>
> **遇到连接问题时再看**：Windows 对网络下载的 zip 打 Mark-of-the-Web 标记，个别环境可能阻 DLL 加载。解锁：`Get-ChildItem . -Recurse -File | Unblock-File`。详见 §5 排障。

## 1. WorkBuddy

> 完整流程：解压（§0，已完成）→ 配置连接器 → 启动宿主（自动装桥）→ 启动浩辰 → 开始使用。

### 1.1 配置连接器

**第 1 步**：**设置 → 连接器 → 自定义 MCP /「MCP 服务管理」面板**：

![WorkBuddy 找到连接器配置页面](../figures/install/workbuddy-02-install-找到连接器配置页面.png)

**第 2 步**：在面板里粘贴下面的 JSON，然后 **保存** → **返回 MCP 列表** → 点 **信任**（下图五个红字步骤）：

```json
{
  "mcpServers": {
    "cad-mcp-for-gstarsoft": {
      "command": "E:\\cad-mcp-for-gstarsoft-win-x64\\server\\CadMcp.Server.exe",
      "args": ["--transport", "stdio"],
      "env": {
        "CADMCP_FAMILY": "gstarsoft"
      }
    }
  }
}
```

> **粘贴前只改一处**：把 `E:\\cad-mcp-for-gstarsoft-win-x64` 换成你自己的解压目录（见 §0）；JSON 里的反斜杠要保持两个。
> `cad-mcp-for-gstarsoft` 只是显示名——它会成为工具前缀（`mcp__cad-mcp-for-gstarsoft__*`）。

![WorkBuddy 连接器配置](../figures/install/workbuddy-03-install-连接器配置.png)

> **WorkBuddy 特别注意**：它不读 `~/.workbuddy/mcp.json`（走透明代理），必须在 UI 的「MCP 服务管理」面板里添加才生效。
>
> **同一 server 只注册一个连接器**。若工具列表里出现多个前缀（`mcp__cad-mcp-for-gstarsoft__`、`mcp__gstar__`、`mcp__gstarlianjieqi__` 等），说明注册了多份——保留一份即可，否则工具会重复注入。

### 1.2 连接浩辰

配置完成后，**启动宿主**（宿主拉起 server，server 首启自动完成装桥——检测浩辰版本 → 部署壳与依赖 → 写注册表自启动键，无需任何手动操作），然后在对话里发送：

> 检查浩辰 CAD 连接状态

**首次发送 = 触发自动初始化。** 此时浩辰大概率还没启动，AI 会返回 `TARGET_NOT_FOUND`——**这是正常流程，不是故障**：

![WorkBuddy 首次会话自动初始化](../figures/install/workbuddy-04-install-开始会话自动初始化.png)

1. **启动浩辰**，打开或新建一张图（`Ctrl+N`）——壳被浩辰按注册表键加载（无信任弹窗），写启动日志与发现文件
2. 宿主里**新建会话**（工具列表在会话建立时注入，刷新旧会话无效），再发一次「检查浩辰 CAD 连接状态」→ 看到连接成功：

```json
{ "ok": true, "pid": 12345, "acad_version": "2026", "host": "gstarsoft",
  "active_document": "Drawing1.dwg", "process_start_utc": "..." }
```

### 1.3 开始使用

用自然语言画图、提取全实体信息——下图演示绘制五几何图形并提取全部实体：

![WorkBuddy 演示：绘制五几何图形并提取全实体信息](../figures/install/workbuddy-05-demo-开始使用1.png)

再画一条线收尾（`gcad_create_line`，`p1`/`p2` 是 `{"x":…,"y":…}` 点对象，**不是 4 个独立数字**）：

![WorkBuddy 工具清单演示](../figures/install/workbuddy-06-demo-开始使用2.png)

## 2. 豆包工作

> 完整流程：解压（§0，已完成）→ 新建自定义连接器 → 启动宿主（自动装桥）→ 启动浩辰 → 开始使用。
> 该宿主逐字段填表。

### 2.1 配置连接器

**第 1 步**：入口 **连接器 → 添加 MCP → 自定义**：

![豆包工作 解压](../figures/install/doubaowork-01-install-安装包解压.png)

![豆包工作 打开连接器配置界面（一）](../figures/install/doubaowork-02-install-打开连接器配置界面1.png)

![豆包工作 打开连接器配置界面（二）](../figures/install/doubaowork-03-install-打开连接器配置界面2.png)

**第 2 步**：连接器表单逐项填（该宿主没有 JSON 框）：

| 字段 | 值 |
|---|---|
| 服务器名称 | `CAD-MCP for GStarCAD`（随便填） |
| 传输类型 | `STDIO` |
| 命令 | `E:\cad-mcp-for-gstarsoft-win-x64\server\CadMcp.Server.exe`（换成你的解压目录，见 §0） |
| 参数 | 留空（server 默认就是 stdio） |
| 环境变量 | `CADMCP_FAMILY` = `gstarsoft` |

![豆包工作 连接器配置](../figures/install/doubaowork-04-install-连接器配置.png)

### 2.2 连接浩辰

**启动宿主**（自动装桥），对话里发送「检查浩辰 CAD 连接状态」。首次 `TARGET_NOT_FOUND` 是正常流程：

![豆包工作 首次会话自动初始化](../figures/install/doubaowork-05-install-开始会话自动初始化.png)

1. **启动浩辰**，打开或新建一张图
2. 宿主里**新建会话**，再发一次 → 连接成功

### 2.3 开始使用

用自然语言画图、提取实体信息：

![豆包工作 演示](../figures/install/doubaowork-06-demo-开始使用.png)

## 3. 千问办公

> 完整流程：解压（§0，已完成）→ 配置连接器 → 启动宿主（自动装桥）→ 启动浩辰 → 开始使用。

### 3.1 配置连接器

**第 1 步**：入口 **连接器管理 → 自定义 MCP**：

![千问办公 解压](../figures/install/qwenwork-01-install-安装包解压.png)

![千问办公 打开连接器配置界面](../figures/install/qwenwork-02-install-打开连接器配置界面.png)

**第 2 步**：**添加 → 粘贴 JSON**（「通过 JSON 导入」），把下面这段粘进去，点 **导入**：

```json
{
  "mcpServers": {
    "cad-mcp-for-gstarsoft": {
      "command": "E:\\cad-mcp-for-gstarsoft-win-x64\\server\\CadMcp.Server.exe",
      "args": ["--transport", "stdio"],
      "env": {
        "CADMCP_FAMILY": "gstarsoft"
      }
    }
  }
}
```

> 把 `E:\\cad-mcp-for-gstarsoft-win-x64` 换成你的解压目录（见 §0），反斜杠保持两个。

![千问办公 连接器配置](../figures/install/qwenwork-03-install-连接器配置.png)

### 3.2 连接浩辰

**启动宿主**（自动装桥），对话里发送「检查浩辰 CAD 连接状态」。首次 `TARGET_NOT_FOUND` 是正常流程：

![千问办公 首次会话自动初始化](../figures/install/qwenwork-04-install-开始会话自动初始化.png)

1. **启动浩辰**，打开或新建一张图
2. 宿主里**新建会话**，再发一次 → 连接成功

### 3.3 开始使用

用自然语言画图、提取属性：

![千问办公 演示（一）](../figures/install/qwenwork-05-demo-开始使用.png)

![千问办公 演示（二）](../figures/install/qwenwork-06-demo-开始使用2.png)

## 4. Trae

> 完整流程：解压（§0，已完成）→ MCP 手动配置 → 启动宿主（自动装桥）→ 启动浩辰 → 开始使用。

### 4.1 配置连接器

**第 1 步**：入口 **设置 → MCP → 添加**：

![Trae 解压](../figures/install/Trae-01-install-安装包解压.png)

![Trae 打开连接器配置界面](../figures/install/Trae-02-install-打开连接器配置界面.png)

**第 2 步**：**添加 → 手动配置**（「从 MCP Servers 的介绍页面复制配置 JSON…粘贴到输入框中」），粘下面这段，点 **确认**：

```json
{
  "mcpServers": {
    "cad-mcp-for-gstarsoft": {
      "command": "E:\\cad-mcp-for-gstarsoft-win-x64\\server\\CadMcp.Server.exe",
      "args": ["--transport", "stdio"],
      "env": {
        "CADMCP_FAMILY": "gstarsoft"
      }
    }
  }
}
```

> 把 `E:\\cad-mcp-for-gstarsoft-win-x64` 换成你的解压目录（见 §0），反斜杠保持两个。

![Trae 连接器配置](../figures/install/Trae-03-install-连接器配置.png)

### 4.2 连接浩辰

**启动宿主**（自动装桥），对话里发送「检查浩辰 CAD 连接状态」。首次 `TARGET_NOT_FOUND` 是正常流程：

![Trae 首次会话自动初始化](../figures/install/Trae-04-install-开始会话自动初始化.png)

1. **启动浩辰**，打开或新建一张图
2. 宿主里**新建会话**，再发一次 → 连接成功

### 4.3 开始使用

用自然语言画图、读图、查询工具清单：

![Trae 演示](../figures/install/Trae-05-demo-开始使用.png)

![Trae 工具清单演示](../figures/install/Trae-06-demo-工具清单演示.png)

## 5. 疑难排查

### 5.1 唯一权威日志

```powershell
$all = Get-Content "$env:LOCALAPPDATA\cad-mcp-diag\boot-gcad.log"
foreach ($p in ($all | Select-String 'pid=(\d+)' | ForEach-Object { $_.Matches[0].Groups[1].Value } | Select-Object -Unique)) {
  "===== pid=$p ====="; $all | Where-Object { $_ -match "pid=$p " } | Select-Object -Last 8
}
```

**日志最后一条的位置 = 失败点**：

| 最后出现的标记 | 含义 | 处置 |
|---|---|---|
| **`boot-gcad.log` 不存在、任务管理器里也从未出现 `CadMcp.Server.exe`** | **server 根本没起来——不是桥的问题** | **先查 .NET 8 运行时**：`dotnet --list-runtimes`；无 `Microsoft.NETCore.App 8.x` 就先装再重试（见文首环境要求）。装好后仍无日志，再查宿主里 `command` 路径是否指对 |
| 该 pid 完全无记录 | 浩辰没加载本 DLL | 查键：`Test-Path (Get-ItemProperty <键>).LOADER`；可 `NETLOAD` 手工试 |
| `① module loaded` 后断 | 模块加载了但扩展点未被扫描 | 壳与版本不匹配（2023 必须用 `gcad23`） |
| `② Initialize entered` 后断 | 崩在依赖自检前 | 看 `⓪ u` / `⓪ b` 行 |
| `② c DEPS BROKEN` | 依赖自检主动跳过，**CAD 保活** | 见 5.2 |
| 停在 `③ s stepN` | 崩在六步第 N 步 | 报 issue 附该段日志 |
| `⑤ Initialize OK` | **桥已在进程内服务（正常）** | 之后 `gcad_health` 应返回 `ok=true` |
| `⑥ / ⑥b / ⑥c` | 正常卸载（关图/关 CAD） | 正常，不是崩溃 |

### 5.2 依赖自检失败（`② c DEPS BROKEN`）

原因：`deploy\<shell>\` 里的依赖组被旧版本污染（历史上 net8 版 `System.Text.Json.dll`(676,648) 覆盖 net48 版(644,888)，导致 2024/2025 一启动就闪退）。

处置（顺序不可变）：

```powershell
# 1. 关全部浩辰 + 全部宿主
Get-Process gcad,CadMcp.Server -ErrorAction SilentlyContinue | Stop-Process -Force

# 2. 删部署整目录（让 server 按壳隔离重建）
Remove-Item "$env:LOCALAPPDATA\cad-mcp-gstarsoft\deploy" -Recurse -Force

# 3. 重启宿主（首启重建 deploy + 重写注册表 LOADER），再启动浩辰
```

自查布局（新布局下 `System.Text.Json.dll` 只应出现在 net48 壳目录、且为 644,888 字节）：

```powershell
Get-ChildItem "$env:LOCALAPPDATA\cad-mcp-gstarsoft\deploy" -Recurse -Filter System.Text.Json.dll |
  Select-Object FullName, Length
```

### 5.3 桥在线、管道在，但 `gcad_health` 报 `TARGET_NOT_FOUND`

v1.0.0 起 server 会扫描 `%LOCALAPPDATA%\cad-mcp-*\discovery` 并用 `host` 字段甄别，**不再依赖手工填 env**。若仍报错，先确认发现文件真的存在：

```powershell
Get-ChildItem "$env:LOCALAPPDATA\cad-mcp-gstarsoft\discovery" -Filter *.json |
  ForEach-Object { "--- $($_.Name) ---"; Get-Content $_.FullName -Raw }
```

文件内应有 `"host": "gstarsoft"` 且 `"pid"` 与运行中的 `gcad.exe` 一致。

### 5.4 会话里模型不调 `gcad_health`，反而去查进程/COM

原因是连接器缺少说明性元数据时代的旧问题。v1.0.0 包内已附 `SKILL.md` + `connector-meta.json`（其中 `examples_zh` 第一条就是「检查浩辰 CAD 连接状态」），且 `gcad_health` 描述以「检查浩辰 CAD 连接状态」开头。若仍发生，检查：

- 宿主是否加载了本包的 `skills\` 目录 / `connector-meta.json`
- 是否注册了多份连接器（导致描述冲突）

### 5.5 装桥没发生（server 首启 Skipped / Deferred）

装桥状态自检：`%TEMP%\gcad-bootstrap-status.txt`。三种非成功态与处置：

| 状态 | 含义 | 处置 |
|---|---|---|
| `Skipped: no GStarCAD detected` | 注册表根键下没扫到 R23/R24/R25/R26 任一版本腿 | 确认浩辰确已安装且能正常启动；装好后**重启宿主**（server 重跑装桥） |
| `Skipped: shell sources missing` | 包内 `shells\` 缺件或解压不完整 | 用 `.sha256` 校验 zip 后重新解压；再起宿主 |
| `Deferred: … locked by running GStarCAD` | 键已写，但壳 DLL 被运行中的浩辰锁定未更新 | 关浩辰 → 重启宿主（下次首启补齐部署），再启动浩辰 |

### 5.6 DLL 加载被阻 / 装桥反复 `Deferred`（Mark-of-the-Web）

Windows 对网络下载的 zip 打 Mark-of-the-Web 标记，个别环境会阻壳 DLL 加载（表现为装桥反复 Deferred、或浩辰加载 DLL 后 `① module loaded` 前断）。

```powershell
# 查是否有 Zone.Identifier（有输出 = 被标记）
Get-Item .\shells\gcad26\gcad26.dll -Stream * -ErrorAction SilentlyContinue |
  Where-Object Stream -eq 'Zone.Identifier'

# 有标记则一次性解锁整个目录
Get-ChildItem . -Recurse -File | Unblock-File
```

另两处 Windows 层提示：PowerShell 脚本统一加 `-ExecutionPolicy Bypass`（默认 Restricted）；首次运行 `CadMcp.Server.exe` 若 SmartScreen 弹窗，点「仍要运行」。

> 以上任一情形都可改用手动安装脚本兜底——脚本缺件**显式报错不静默**，且逐步输出部署与写键过程，见 §6。

## 6. 附录：手动安装脚本（排障用，可选）

> 默认路径（server 首启自动装桥）**不需要本脚本**。适用场景：
>
> - §5.5 的 `Skipped` / `Deferred` 需要显式诊断时（脚本缺件硬报错，不静默）
> - 多版本并存需要逐版本显式控制时（`-Shell` 一次一壳）
> - 想逐步看到「源定位 → 部署 → 写键」输出时

```powershell
cd E:\cad-mcp-for-gstarsoft-win-x64
powershell -ExecutionPolicy Bypass -File .\installer\install-gstarsoft.ps1 -Shell gcad26 -SourceDir .
```

- `-Shell` 按版本选 `gcad23` / `gcad2425` / `gcad26`；多版本并存各跑一次
- 部署目标与写键逻辑与自动装桥**完全相同**（同一 deploy 目录、同一注册表键）——幂等，自动装桥之后再跑只是重写相同内容
- 脚本只输出宿主接线参数，**不代替宿主配置**（§1.1 的连接器添加仍需在宿主 UI 完成）

**卸载**：

```powershell
powershell -ExecutionPolicy Bypass -File .\installer\uninstall-gstarsoft.ps1 -Shell all
# 只删键、保留部署目录：加 -KeepDeploy
```

宿主里的连接器条目需手动删除（各宿主 UI 内删）。

## 7. 反馈

GitHub Issue 或邮件 `woody0123@126.com`。
