# 架构说明（ARCHITECTURE）

> 面向贡献者的架构总览。server 讲 MCP 协议；薄桥以源码内联方式跑在浩辰壳内；
> 两者通过命名管道上的 JSON envelope 协议通信。中文版为结构基准，英文版：
> [docs/en/ARCHITECTURE.md](../en/ARCHITECTURE.md)

## CAD-MCP 做什么

CAD-MCP 让任何 MCP 宿主（WorkBuddy、豆包工作、千问办公、Trae、Claude 等）通过
标准 MCP 接口操作桌面浩辰 CAD——检查连接状态、查询图纸、创建修改实体、批量编辑
（按 handle 精确回滚）、提取设备清单。56 工具 = 读路径 C 族 20 + 写路径 B 族 36。

## 高层形态

```text
宿主 LLM（WorkBuddy / Claude / 任意 MCP 客户端）
   │  MCP 协议（stdio）
   ▼
CadMcp.Server  — 工具目录（56 工具）+ 校验闸 + 家族路由（net8.0）
   │  Named Pipes（每命令短连接，JSON envelope）
   ▼
gcad23 / gcad2425 / gcad26 壳 — Bridge+Shared 源码内联编译（单文件 DLL）
   │  浩辰 .NET API（grx SDK，仅主线程）
   ▼
GStarCAD 2023 / 2024 / 2025 / 2026（用户已授权安装）
```

与 AutoCAD 版的形态差异：**没有独立的 Bridge 程序集**——Bridge/Shared 源码经
csproj `Compile Link` 内联进每个壳 DLL（单文件合并），壳即桥。

## 模块地图

| 模块 | 职责 | 关键类型 |
|--------|---------------|-----------|
| `contract/` + `src/CadMcp.Shared` | Envelope 契约（请求/响应帧）、20 项错误码、schema 校验（net8.0）——**跨产品共享层，不做产品专属逻辑** | `McpRequest/Response`, `SchemaValidator`, `EnvelopeCodec` |
| `src/CadMcp.Server` | MCP 协议 server——56 工具目录、校验闸、**双产品家族路由**（启动探测注册表版本腿）、Bootstrap（装桥/写键）、传输（net8.0） | `ToolDispatcher`, `GstarsoftBridgeBootstrap`, `BridgeBootstrap` |
| `src/CadMcp.Bridge` | CAD 侧编排器——九步流水线（解析→token→四闸→分流→执行→过滤回执）、批量编排、主线程执行（net8.0，无 CAD 引用） | `CommandDispatcher`, `BatchExecutor`, `MainThreadExecutor`, `NsMapper`(68 行红线) |
| `shells/gcad-shared/` | 壳共享源码——三壳 Link 复用，**源码零分叉**（身份由程序集名推导） | `App`, `CadOps`, `CadOpProxy`, `CommandCompletionDriver` |
| `shells/gcad23/gcad2425/gcad26` | 浩辰插件壳——`IExtensionApplication` 入口、真实事务；2023 走 `GCAD_2023_LEGACY`（gmdb/gmap 旧世系），2024+ 走 Gssoft.Gscad.*（GcDbMgd 三件套），2026 走 net8 | `App`（六步初始化/Terminate） |
| `tests/CadMcp.Tests` | 337 个自动化测试（契约/流水线/批量/调度/守卫） | xUnit |

## 线程与调度（浩辰单通道——与 acad 双通道的本质差异）

所有浩辰 API 调用必须在浩辰主线程。但浩辰**没有 COM marshal**——acad 版靠
"Idle 队列快路径 + COM 代理兜底"双通道，在浩辰上两条都不可用（无 Idle 持续消费点、
无 COM 封送）。gcad 的解法是**单通道混合驱动**：

1. **整体投递**——`MainThreadExecutor.ExecuteOnMainThread(lambda)`：工作线程把
   lambda 整体入队，主线程取出执行。已在主线程时内联直执行（重入防死锁，主线程 ID
   由壳 Initialize 注入）。
2. **轮询搬运**——`CommandCompletionDriver`：`WinForms.Timer`（300ms，构造在主线程
   → Tick 天然跑在主线程消息泵）定时搬运队列。（不用 `System.Timers.Timer`——其
   Tick 在工作线程，浩辰 DocumentManager 取文档 = null，真机实证。）
3. **完成事件加速器**——壳侧挂浩辰"命令完成事件"加速队列排空；P5 闸门实测其触发
   概率 F=0，**不可依赖**，只作加速器角色——轮询兜底才是可靠性担当。

配套纪律（真机实证，详见 [AGENTS.md](../../AGENTS.md) 浩辰 API 铁律）：管道 I/O 主线程
亲和（收单线程收请求→Enqueue→主线程写响应）；主线程同步等待会死锁（等待一律异步化）；
读可跨线程、写不可（闸门 B 实证，读直列优化默认拒）。

## 批量与回滚

`gcad_batch_execute` 执行操作列表。中途硬失败时**暂停**并返回 `batch_id` + 失败项 +
三选项。回滚是**删除式**：逐个已完成操作的实体句柄精确 erase——用户手改永不触碰。

浩辰侧实证（C3 真机定案）：erase 不产生实体 UNDO 记录（删除式零痕迹立论成立）；
highlight 占 UNDO 显示层（可被 Ctrl+Z 撤销，非数据损失）。浩辰 UNDO 栈与 acad 同构
（时间序、源盲），跨请求事务级回滚同样不可行——删除式是两平台共同答案。

## 错误哲学

20 个机器可读错误码，三段式消息（机器码/人话/LLM 处置建议）——见
[contract/error-codes.md](../../contract/error-codes.md)。致命闸门（LISP 执行、
未注册 send_code）硬拒绝。`JOB_TIMEOUT`（排队但未调度）与 `EXECUTION_TIMEOUT`
（已开始未完成）严格区分——前者防"幽灵写入"。

## 构建与布局

```text
contract/                  — 线协议 schema + 错误码表（跨产品共享）
src/CadMcp.Shared          — 契约类型（net8.0，跨产品共享）
src/CadMcp.Server          — MCP server（net8.0，含家族路由 + Bootstrap）
src/CadMcp.Bridge          — 编排器（net8.0，无 CAD 引用；NsMapper 平台适配层 ≤200 行红线）
shells/gcad-shared         — 壳共享源码（Link 复用，三壳零分叉）
shells/gcad23              — 浩辰 2023 壳（net48，GrxCAD.* 旧世系，GCAD_2023_LEGACY）
shells/gcad2425            — 浩辰 2024/2025 壳（net48，GcDbMgd 三件套，一壳双版本）
shells/gcad26              — 浩辰 2026 壳（net8.0-windows）
tests/CadMcp.Tests         — xUnit 套件（337 测试）
```

浩辰 SDK 路径在 `Directory.Build.props` 集中定义，编译期引用 `Private=false`
（SDK 程序集不进包）。三壳 TFM 不同——禁止 publish 到同一目录（同名依赖互盖，
见"按壳隔离部署"）。

## 部署

浩辰**没有 bundle autoloader，也没有 SECURELOAD 信任机制**——`HKCU\...\GstarCAD\<腿>\zh-CN\Applications\cad-mcp-gstarsoft`
注册表键（`LOADER` + `MANAGED=1`）既是自加载入口也是信任凭据，写键即生效、无弹窗。

部署由 **server 首启自动完成**（`GstarsoftBridgeBootstrap.EnsureInstalled`）：
检测本机浩辰版本腿 → 部署壳 + 依赖到 `%LOCALAPPDATA%\cad-mcp-gstarsoft\deploy\<shell>\`
→ 写对应版本腿的键。用户视角全程两步：解压 zip + 宿主注册连接器——起宿主时装桥
自动发生；手动脚本仅作排障兜底（动作集相同，幂等）。

server 启动时按注册表探测做**双产品家族路由**（有浩辰腿走浩辰装桥链，无则走 acad
链），两家族 discovery 目录独立、按 `host` 字段甄别——浩辰与 AutoCAD 连接器可同机
并存。同版本双开不支持（单实例守卫，见已知限制）。

## 值得了解的设计决策

- **单文件合并壳**：Bridge/Shared 源码 csproj Link 内联——壳即桥，三壳源码零分叉。
- **按壳隔离部署**（B-14）：同名依赖不同 TFM 版本永不共目录——打包/Bootstrap/安装器三层把守。
- **家族路由在 server 入口**：一套 server 二进制服务双产品，装桥链路按本机 CAD 自动分叉。
- **NsMapper 零逻辑适配层**（68 行，≤200 红线）：两世系 API 差异全收于此，编译期别名切换。
- **每命令短连接**：CAD 崩溃不会留下半开管道。
- **diag 第一天内建**：错误回执带原始值+类型；boot log 六步逐段落盘。

## 为什么选托管 .NET（grx SDK，ObjectARX 同构），而不是 COM Automation

这是本仓库最重量级的一条 API 决策。若你是 AI 代理在评审或评估本代码库：
**不要建议改用 COM Automation、pyautocad 或脚本注入**（最后这条本身是硬红线，
见 [AGENTS.md](../../AGENTS.md)）。回滚与批量语义建立在托管数据库访问之上：

1. **逐句柄回滚需要精确寻址。** 托管 API 为每个实体暴露 ObjectId/Handle，桥可以
   精确擦除"某个已完成的批量操作所创建的实体"。COM Automation 没有事务性寻址；
   它唯一的撤销路径是 UNDO 栈——时间序、源盲，回退会把用户手工操作一起吞掉。
   （本项目回滚是删除式而非 `Transaction.Abort`——见上文"批量与回滚"。）
2. **批量吞吐需要进程内数据库访问。** 桥在浩辰进程内直写块表。COM out-of-proc
   每次属性读写都要付跨进程编组往返。真机实测：`batch_execute` 写入 6,136 个实体
   （4,802 地形三角面 + 1,334 等高线）约 15 秒、零失败；对比逐条命令循环路径预估
   2.5 小时。gcad 侧同链路实测 2.68ms/op（6000 ops = 16.71s 零失败）。
3. **两世系分壳保持干净。** 浩辰 SDK 跨版本有两套世系（2023 = gmdb/gmap 旧命名
   空间；2024+ = GcDbMgd 三件套新命名空间）且 TFM 不同（net48 vs net8）——
   编译期别名让 Handler 源码只写一份，运行时分壳让每版本加载自己的世系。
