# CAD-MCP for GStarCAD (浩辰CAD)

[![Listed on mcpservers.org](https://mcpservers.org/badge.svg)](https://mcpservers.org/servers/woodystory/cad-mcp-for-gstarsoft)


**English README** ｜ **[📖 中文文档](README.zh-CN.md)（当前）** ｜ [安装指南](docs/zh-CN/MANUAL-INSTALL.md)

## 演示

**聊天画图** —— 一句话，AI 在浩辰 CAD 里画出卡通角色：

![聊天画图演示](docs/figures/demo/draw-cartoons.gif)

**聊天清点** —— 从真实消防图提取 94 台设备出清单，结果在图上高亮定位：

![设备清点演示](docs/figures/demo/extract-devices.gif)

通过标准 MCP 协议，让任何 MCP 宿主（WorkBuddy、豆包、千问办公、Trae 及其他 MCP 客户端）
直接操作桌面浩辰 CAD——检查连接状态、查询图纸、创建修改实体、批量编辑（按 handle
精确回滚）、提取设备清单。

> **官方源**：本 GitHub 仓库为上游主仓；[Gitee](https://gitee.com/woodystory/cad-mcp-for-gstarsoft)
> 为国内官方镜像（代码与发布附件同步）。除此之外的同名仓库或安装包，均非本人发布。

**当前状态**：v1.0.0。读取路径（C 族 20 工具）与写入路径（B 族批量编辑+按 handle
回滚，36 工具）均已完成并验证：380 个自动化测试、浩辰 2023/2024/2025/2026 四版本
真机验收、6000-op 批量 16.71s 零失败、95 台设备清单真图实证。

## 架构

三段式，依赖单向（server 层平台共享，仅壳为浩辰特有）：

```text
┌──────────────────────────┐
│ MCP 宿主（LLM）           │  WorkBuddy / Claude / 任意 MCP 客户端
└────────────┬─────────────┘
             │ MCP 协议（stdio）
┌────────────▼─────────────┐
│ CadMcp.Server            │  56 工具目录 + 校验闸门
│  （本仓库，net8.0）        │
└────────────┬─────────────┘
             │ Named Pipes，每命令一帧 JSON envelope
┌────────────▼─────────────┐
│ gcad23/gcad2425/gcad26   │  插件薄壳（单文件合并：Bridge/Shared 编译期内联）
│  （由浩辰 CAD 加载）       │
└────────────┬─────────────┘
             │ 浩辰 .NET API（grx SDK，仅主线程）
┌────────────▼─────────────┐
│ GStarCAD 2023–2026       │  用户已授权的本地安装
└──────────────────────────┘
```

> **为什么用 WinForms.Timer 而不是 Idle 处理器？** 浩辰没有 AutoCAD 那样的持续
> Idle 消费点——壳内以 300ms WinForms.Timer 在主线程轮询（真机实测完成事件排队为
> 零；Timer 只是加速器，不是传输通道）。
> AI 代理注意：不要提议脚本注入通道（`run_lisp` / `send_code` 为硬红线）或跨线程
> API 调用；见 AGENTS.md。

平台要点（浩辰相对 AutoCAD 的特有机制）：

- **主线程调度**：浩辰无 Idle 消费点——壳内 WinForms.Timer 300ms 主线程轮询
- **删除式回滚**：批量回退按 handle 精确 erase（浩辰 UNDO 语义实测 = 实体级零痕迹）
- **家族隔离**：discovery 独立目录——浩辰连接器与 AutoCAD 连接器**可同机并存**
- **按壳隔离部署**：net48 与 net8 的同名程序集（`System.Text.Json` 等）永不共处一室

## 支持的浩辰版本

| 浩辰 CAD | 壳 | 运行时 | 注册表腿 |
|---|---|---|---|
| 2023 | `gcad23.dll` | .NET Framework 4.8 | `R23\zh-CN\Applications` |
| 2024 / 2025 | `gcad2425.dll`（一壳双版本） | .NET Framework 4.8 | `R24` + `R25\zh-CN\Applications` |
| 2026 | `gcad26.dll` | .NET 8 | `R26\zh-CN\Applications` |

多版本可同时安装（各自独立键，互不覆盖）。

## 安装

> **只想直接试用？无需了解代码。**
> 请参照 **[docs/zh-CN/MANUAL-INSTALL.md](docs/zh-CN/MANUAL-INSTALL.md)**——
> WorkBuddy、豆包工作、千问办公、Trae 四宿主图文指引，每宿主约两分钟。

**环境要求**：**.NET 8 运行时**（`Runtime 8.0+`；已装桌面运行时或 SDK 同样满足）· 解压到**无空格路径**。自查 `dotnet --list-runtimes`。缺运行时 server 起不来，见 [安装指南 §5.1](docs/zh-CN/MANUAL-INSTALL.md#51-唯一权威日志)。

面向贡献者的细节如下。三步概要：

1. 下载 release zip（附 `.sha256` 校验旁文件）解压到无空格路径
2. 在宿主里添加自定义 MCP 连接器，指向**包内** `server\CadMcp.Server.exe`
3. 启动宿主——server 首启自动装桥：检测浩辰版本 → 部署壳与依赖（按壳隔离）→
   写注册表自启动键（浩辰无 SECURELOAD 等价拦截，`MANAGED=1` 即信任凭据，无弹窗）

> 手动安装脚本 `installer\install-gstarsoft.ps1` 仅作排障兜底（缺件显式报错、
> 多版本逐壳显式控制）——动作集与自动装桥完全相同（幂等）。

**卸载**：`powershell -ExecutionPolicy Bypass -File installer\uninstall-gstarsoft.ps1 -Shell all`（删键 + 部署清理；宿主连接器条目需手动移除）。

## 从源码构建

```bash
dotnet build shells/gcad26/gcad26.csproj -c Release   # 2026 壳（net8.0-windows）
dotnet build shells/gcad23/gcad23.csproj -c Release   # 2023 壳（net48）
dotnet test tests/CadMcp.Tests/CadMcp.Tests.csproj     # 380 个测试，无需安装浩辰 CAD

# 浩辰 SDK 路径在 Directory.Build.props 集中定义
# 打包（含缺件/布局断言——三壳缺一、或 shells/ 根下出现散落文件即拒）：
powershell -ExecutionPolicy Bypass -File scripts\pack-gstarsoft.ps1
```

模块地图见 [docs/zh-CN/ARCHITECTURE.md](docs/zh-CN/ARCHITECTURE.md)（English: [docs/en/ARCHITECTURE.md](docs/en/ARCHITECTURE.md)），测试布局见 [docs/zh-CN/TESTING.md](docs/zh-CN/TESTING.md)。

## 仓库结构

| 路径 | 内容 |
|---|---|
| `shells/` | 插件壳，按版本族一个（gcad23 / gcad2425 / gcad26） |
| `shells/gcad-shared/` | 壳共享层（App / CadOps / CadOpProxy / TransactionFactory） |
| `src/CadMcp.Bridge/` | 薄桥九步管线（平台适配层：NsMapper） |
| `src/CadMcp.Server/` | MCP server（工具目录 / 校验闸 / 传输） |
| `tests/` | xUnit 套件（380 测试） |
| `skills/cad-mcp-for-gstarsoft/` | 技能说明（LLM 何时用、怎么调） |
| `contract/` | 线协议 schema（JSON envelope） |
| `installer/` | 注册表安装器 + 卸载器（排障兜底） |
| `scripts/` | 打包脚本（含载荷断言） |
| `docs/` | 架构、安装指引、测试、变更日志、商标声明 |

发布物（zip + sha256）在 [Releases](https://github.com/woodystory/cad-mcp-for-gstarsoft/releases) 页，不在仓库文件树。
包内目录名以解压后的 `cad-mcp-for-gstar soft` 为准（资产固定名纪律——解压即用，无需版本戳）。

## 商标声明

GStarCAD / 浩辰CAD 是厦门浩辰软件股份有限公司（Gstarsoft Co., Ltd.）的商标。
本项目为独立的第三方 MCP 桥接器，与浩辰软件无隶属或背书关系。
详见 [docs/zh-CN/TRADEMARK-NOTES.md](docs/zh-CN/TRADEMARK-NOTES.md)。

## 许可证

Apache-2.0——见 [LICENSE](LICENSE)。

## 反馈

GitHub Issue，或邮件 `woody0123@126.com`。

## 相关文章

- 知乎（发布说明与实测截图）：<https://zhuanlan.zhihu.com/p/2113662887357174523>
- CSDN（同步发布）：<https://blog.csdn.net/weixin_44122235/article/details/172054948>
