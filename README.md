# CAD-MCP for GStarCAD (浩辰 CAD)

> 中文文档：[README.zh-CN.md](README.zh-CN.md)

从任意 MCP 宿主（WorkBuddy、豆包、Trae、千问办公及其他 MCP 客户端）驱动桌面浩辰 CAD——查询图纸、创建与修改实体、批量编辑（精确按 handle 回滚）、提取设备清单。

> **官方来源**：本 GitHub 仓库为上游；Gitee 仓库为官方镜像（代码与发布资产同步）。其他同名仓库或安装包均非维护者发布。

**Status**: g1.0 — 浩辰平台首个插件薄桥级实现（read path C 族 + write path B 族批量编辑/删除式回滚）。284 自动化测试，浩辰 2026 真机验收（15-op 批量回滚零残留），C 族设备清单提取 95 台真图实证。

## Architecture

三段式，依赖单向（与 acad 版同构——server/contract 共享，壳独立）：

```text
┌──────────────────────────┐
│ MCP host (LLM)           │  WorkBuddy / 豆包 / 任意 MCP 客户端
└────────────┬─────────────┘
             │ MCP protocol (stdio)
┌────────────▼─────────────┐
│ CadMcp.Server            │  工具目录 + 校验闸（跨平台共享层）
└────────────┬─────────────┘
             │ Named Pipes, JSON envelope per command
┌────────────▼─────────────┐
│ gcad2x.dll               │  浩辰壳：单文件合并（Bridge/Shared 内联）
│  (loaded by GStarCAD)    │  WinForms.Timer 主线程调度（浩辰无 Idle 消费点）
└────────────┬─────────────┘
             │ GStarCAD .NET API (grx SDK, main-thread only)
┌────────────▼─────────────┐
│ GStarCAD 2023/2024/2025/2026 │  用户正版安装
└──────────────────────────┘
```

平台要点（与 acad 版的差异，详见 docs/）：

- **主线程调度**：浩辰无 acad Idle 持续消费点——壳内 WinForms.Timer 300ms 主线程轮询（P5 实测完成事件 F=0，仅作加速器）
- **删除式回滚**：批量回退按 handle 精确 erase（浩辰 UNDO 语义实测=实体级零痕迹，与 acad 同构）
- **单文件合并壳**：Bridge/Shared 源码编译期内联——每个壳一个 DLL，无 bundle

## Supported GStarCAD versions

| 浩辰 CAD | Shell | 注册表腿 |
|---|---|---|
| 2023 | `gcad23.dll`（net48 世系） | `R23\zh-CN\Applications` |
| 2024 / 2025 | `gcad2425.dll`（一壳双版本） | `R24` + `R25\zh-CN\Applications` |
| 2026 | `gcad26.dll` | `R26\zh-CN\Applications` |

安装器按 `-Shell` 参数写对应版本腿（多版本并存各自独立键）。

## Installation

> **只想用？** 跟随 **[装通协议](docs/release/gstarcad-install-protocol.md)**——四宿主分宿主指引 + 安全预检 + 计时口径，约 2 分钟/宿主。

简述：

1. 下载 release zip（附 sha256）解压到无空格路径
2. `powershell -ExecutionPolicy Bypass -File installer\install-gstarsoft.ps1 -Shell gcad26`
   （写注册表自启动键——浩辰**无 SECURELOAD 等价拦截**，MANAGED=1 免提示；脚本自动检测浩辰运行状态）
3. 启动浩辰 → 宿主加自定义 MCP 连接器：`command` = `deploy\CadMcp.Server.exe`、`args` = `["--transport","stdio"]`、**`env` 必须含 `"CADMCP_FAMILY": "gstarsoft"`**（家族隔离目录——缺此 env 会 TARGET_NOT_FOUND）
4. 发 `gcad_health` 验证：期待 `ok:true + acad_version:<年份> + host:gstarsoft`

**卸载**：`installer\uninstall-gstarsoft.ps1`（删键 + 部署清理；宿主连接器配置需手动移除）。

## Building from source

```powershell
# 三壳 + server 全量构建
dotnet build shells/gcad26/gcad26.csproj -c Release   # 2026 壳（net8.0-windows）
dotnet build shells/gcad23/gcad23.csproj -c Release   # 2023 壳（net48）

# 浩辰 SDK 路径在 Directory.Build.props 集中定义（SDK/ext20xx）
# 打包（含缺件断言——三壳缺一拒打包）
powershell -ExecutionPolicy Bypass -File scripts\pack-gstarsoft.ps1
```

开发期 netload 手动加载（非必须——注册表自启动为默认形态）。

## Repository layout

```
shells/gcad23|gcad2425|gcad26   三壳（单文件合并——浩辰 SDK 引用）
shells/gcad-shared              壳共享层（App/CadOps/CadOpProxy/TransactionFactory）
src/CadMcp.Bridge               薄桥九步管线（与 acad 共享——平台适配层 NsMapper）
src/CadMcp.Server               MCP server（工具目录/校验闸/传输）
installer/                      注册表安装器 + 卸载器
scripts/pack-gstarsoft.ps1      打包（载荷断言）
docs/release/                   发布档案（装通协议/验收记录/审计终表）
```

## Trademark notice

GStarCAD（浩辰 CAD）是厦门浩辰软件股份有限公司的商标。本项目为独立的第三方 MCP 桥接器，与浩辰软件无隶属或背书关系。

## License

与 acad 版同（见 LICENSE）。

## Feedback

Issues on GitHub / Gitee（官方镜像）。
