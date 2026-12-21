---
name: cad-mcp-for-gstarsoft
description: CAD-MCP 操作技能 - 通过自然语言驱动桌面版浩辰CAD（GstarCAD 2023/2024/2025/2026：查连接状态、查询图纸实体、绘图、批量编辑与回滚、设备清单提取）
version: 1.0.0
---

# CAD-MCP for 浩辰 CAD (GStarCAD) — Skill

通过 MCP 工具驱动桌面版浩辰 CAD。所有操作经由本机薄桥插件直达浩辰进程——图纸数据不出本机。

**何时用本技能**：用户提到「浩辰 CAD」「GstarCAD」「浩辰」「检查 CAD 连接状态」「图纸/图元/图层/设备清单」且已安装本连接器时，直接用 `gcad_*` 工具，**不要**去查进程、COM 通道、注册表或 AutoLISP。第一条命令永远是 `gcad_health`。

## 前置状态

- **浩辰 CAD 2023/2024/2025/2026** 任一版本，已启动且打开了至少一张图纸（`Drawing1.dwg` 或已有图）
- 两种运行时并存（安装器自动按版本部署，用户无需选择）：
  - **2023/2024/2025** → 壳 `gcad23` / `gcad2425` 跑在 **.NET Framework 4.8**（浩辰自带，无需另装）
  - **2026** → 壳 `gcad26` 跑在 **.NET 8**（浩辰 2026 安装器自带）；`CadMcp.Server.exe` 侧无脑要求 **.NET 8 Desktop Runtime**（`dotnet --list-runtimes` 可查）
- 薄桥由连接器在 **server 首次启动**时自动部署（`%LOCALAPPDATA%\cad-mcp-gstarsoft\deploy\<shell>\`）+ 写注册表自启动键，失败时 `gcad_health` 回执会带 `bridge` 自检信息
- **版本口径**：CAD 版本以 `gcad_health` 回执的 `acad_version` 字段为准（`2023`/`2024`/`2025`/`2026`）；`host` 字段固定为 `gstarsoft`（家族标识，用于和 AutoCAD 连接器并存时的甄别）

## 家族隔离与并存

| 项 | 浩辰链 | acad 链（对照） |
|---|---|---|
| 家族标识 | `CADMCP_FAMILY=gstarsoft` | `CADMCP_FAMILY=acad25` |
| discovery 目录 | `%LOCALAPPDATA%\cad-mcp-gstarsoft\discovery` | `%LOCALAPPDATA%\cad-mcp-acad25\discovery` |
| 管道前缀 | `cad-mcp-gstarsoft-<token>` | `cad-mcp-acad25-<token>` |
| 自动加载方式 | 注册表 `Applications` 键（`MANAGED=1`，免信任提示） | bundle + `TRUSTEDPATHS`（SECURELOAD） |

- 同机可**同时**安装 acad 与浩辰两个连接器，桥、管道、discovery 三层隔离，互不串连
- `gcad_health` 的 `host` 字段是硬甄别因子：server 只认 `host=gstarsoft` 的发现文件，acad 的实例不会被误绑
- **同一 server 只注册一个连接器**。宿主里出现 `mcp__gstar__` / `mcp__gstarlianjieqi__` 等多个前缀 = 注册了两份，工具会重复注入，删掉多余的

## ⚠️ 批量调用限制（必读）

两层限制，取小的那个：

| 层 | 限制 | 实测 |
|---|---|---|
| 宿主参数体（LLM → MCP） | 单次调用参数体积有限，通常 ≤ 数十 ops | 黏性瓶颈：LLM 逐 token 生成坐标（约 52 tok/s）——**慢在这里，不在浩辰** |
| 服务端软上限 | 单批 500 ops（超出仅警告不拒绝） | 管道直连实测 6000 ops = 16.71s（**2.68ms/op**，0 失败） |

- 大批量任务拆成多次 `gcad_batch_execute`（每次 50 ops 左右较稳），或先 `gcad_create_*` 单条验证语义再批量
- **1.4 秒/500ops 的执行速度**意味着批量不是性能瓶颈：如果一次批量很慢，原因在生成参数或往返轮次，调大单批规模比调小更省时间
- 截断自证：回执中实际执行数与预期不符 → 立即拆分重发

## 工具分类与调用规则

- **C 族（只读）21 条**：随时可调，无副作用
- **B 族（写入）37 条**：修改图纸或建立选择集；**首次写命令会被 `TARGET_UNCONFIRMED` 拦截**，先调一次 `gcad_health` 解锁并建立会话绑定
- **回执计数口径**：写命令回执 `_target.entity_count` = **操作前**指纹（防写错图的绑定戳）；操作后实况用 `gcad_get_doc_info`——勿把写回执计数当"写之后"的数量

> 注：`gcad_select_by_filter`、`gcad_block_intersect` 在运行时归 B 族（会动选择集/需绑定），`gcad_intersect_with` 归 C 族——两者语义相近但门不同，按报错改用另一条即可。

## C 族只读工具（20 条）

| 工具 | 说明 |
|------|------|
| `gcad_health` | **检查浩辰 CAD 连接状态**——回执含 `pid` / `process_start_utc` / `active_document` / `acad_version` / `host`；写命令前先调它，用这些字段构造 `target` |
| `gcad_get_doc_info` | 活动图元信息（文件名、路径、实体数） |
| `gcad_list_layers` | 图层表（名称、颜色、冻结状态） |
| `gcad_list_blocks` | 块定义表 |
| `gcad_list_layouts` | 布局（图纸空间标签）列表 |
| `gcad_list_text_styles` | 文字样式列表 |
| `gcad_query_entities` | 按条件查实体（图层/类型/范围/文字）→ 返回 handle + 属性 |
| `gcad_get_entity` | 按 handle 查单个实体详情 |
| `gcad_read_xdata` | 读扩展数据（XData，按应用名） |
| `gcad_read_xrecord` | 读 XRecord 字典条目 |
| `gcad_search_text` | 按内容子串搜索文字/多行文字实体 |
| `gcad_extract_device_list` | 从布局提取设备清单（EPLAN 风格设备标号）——主场景 |
| `gcad_read_dwg_offline` | 离线读 DWG 文件（无需活动会话）——图层/实体摘要 |
| `gcad_measure_distance` | 两点距离——`p1`/`p2` 均为 `{"x":数字,"y":数字}` |
| `gcad_intersect_with` | 块范围命中判定——`block_name`=块名，`target`=点坐标 `{"x":…,"y":…}`（非句柄） |
| `gcad_point_in_poly` | 点在多边形内判定——`point` 加点数组，至少 3 点 |
| `gcad_highlight_entities` | 高亮实体（隐含选择集） |
| `gcad_zoom_extents` | 缩放到全图范围 |
| `gcad_zoom_window` | 窗口缩放（两角点） |
| `gcad_zoom_to_entity` | 缩放到单个实体 |
| `gcad_get_block_usage_stats` | 全块引用计数表（`direct_refs`+`nested_refs` 双计数）——判定块可否安全删除 |

## B 族写入工具（37 条）

| 工具 | 说明 |
|------|------|
| `gcad_batch_execute` | 批量执行（真事务 + 三选项 + 删除式回退）——`ops` 为对象数组 `[{"cmd":"create_line","params":{…}}, …]` |
| `gcad_resume_batch` | 暂停批量的用户决策恢复：`decision = rollback \| stop \| skip` |
| `gcad_select_by_filter` | 按条件选择实体（建立选择集） |
| `gcad_create_line` | 画线（`p1`/`p2` 点对象） |
| `gcad_create_line3d` | 画三维线段（两个三维点） |
| `gcad_create_circle` | 画圆（圆心 + 半径） |
| `gcad_create_3dface` | 创建三维面（3 或 4 个角点） |
| `gcad_create_arc` | 画弧（圆心 + 半径 + 起止角） |
| `gcad_create_polyline` | 多段线（顶点数组） |
| `gcad_create_spline` | 样条曲线（拟合点，三次） |
| `gcad_create_ellipse` | 椭圆（圆心 + 长轴 + 比例） |
| `gcad_create_hatch` | 填充（预定义图案，单个闭合边界） |
| `gcad_create_text` | 单行文字（DBText） |
| `gcad_create_dimension` | 对齐标注（p1→p2） |
| `gcad_create_block` | 创建块定义（空容器） |
| `gcad_insert_block` | 在指定位置插入块参照 |
| `gcad_block_intersect` | 块范围命中判定（`intersect_with` 同义，B 族门） |
| `gcad_set_block_attr` | 按标签值设置块属性 |
| `gcad_create_layer` | 新建图层（已存在则报错） |
| `gcad_delete_layer` | 删除空图层（被引用则报错） |
| `gcad_set_layer_props` | 修改图层属性（颜色/冻结） |
| `gcad_modify_entity` | 修改实体属性（图层/颜色） |
| `gcad_modify_text` | 修改 DBText/MText 文字内容 |
| `gcad_copy_entity` | 复制实体（基点 → 目标点） |
| `gcad_move_entity` | 移动实体（基点 → 目标点） |
| `gcad_erase_entity` | 按 handle 删除实体 |
| `gcad_set_entity_visibility` | 设置实体可见性开/关 |
| `gcad_write_xdata` | 写扩展数据（XData） |
| `gcad_add_group` | 按 handle 建组 |
| `gcad_delete_group` | 删除命名组 |
| `gcad_create_dwg` | 在指定路径新建空 DWG |
| `gcad_create_dwg2` | 按模板新建 DWG |
| `gcad_new_doc` | 会话内新建空白文档（立即激活） |
| `gcad_open_doc` | 打开文档并激活（成功后自动跟随刷新绑定） |
| `gcad_save_doc` | 保存当前文档 |
| `gcad_saveas_doc` | 另存为 |
| `gcad_get_block_usage_stats` | （见 C 族表——同一工具） |
| `gcad_delete_block_definition` | 按块名删除块定义——仍有引用必拒（自动复核） |
| `gcad_purge_drawing` | 图纸白盒清理——删除未引用块定义+空图层；`dry_run` 默认 `true` 只出快照清单，确认后传 `false` 真执行 |

## 批量编排（batch_execute + resume_batch）

`gcad_batch_execute` 接收 `ops` 数组，在**一个共享事务**中整批执行（不是逐条往返）；任何一项硬失败会暂停并返回三选一决策：

| 决策 | 语义 |
|------|------|
| `rollback` | 全撤零痕迹（按 handle 精确删除，实测与 UNDO 同构） |
| `stop` | 保留已完成项，放弃剩余 |
| `skip` | 跳过失败项，剩余项继续执行 |

回执含 `paused_doc_id`（批所在图指纹）——**切图后 resume 会被 `DOCUMENT_CHANGED` 拒绝**（防误画到别的图），切回原图重发即可。

**配方纪律（PU12 实测收口）**：`purge_drawing` 这类真删型写命令**不进 batch ops**——batch 直调不过写门禁，`dry_run=false` 无独立确认即真删；清理必须单发三步：`dry_run=true` 快照 → 人确认 → `dry_run=false` 执行。

## 错误码速查

| 错误码 | 含义与处置 |
|--------|-----------|
| `TARGET_UNCONFIRMED` | 首次写命令防呆——调一次 `gcad_health` 后重发 |
| `TARGET_NOT_FOUND` | 浩辰未运行，或薄桥未进进程——**先看 `%LOCALAPPDATA%\cad-mcp-diag\boot-gcad.log`**（判读表见下节），再到回执的 `bridge` 字段 |
| `DOCUMENT_CHANGED` | 活动图已切换——切回批所在图重发 |
| `DOCUMENT_UNCONFIRMED` | 活动图未确认——先 `gcad_get_doc_info` 再写 |
| `TARGET_CHANGED` | 活动图/PID 已切换——`gcad_get_doc_info` 确认当前图，重绑重试 |
| `TARGET_LOST` | 目标浩辰已退出——`gcad_health` 确认实例状态后重绑 |
| `AMBIGUOUS_TARGET` | 跨版本双开（如 2023+2026 同时开）——按回执候选列表指定 `pid:<N>` 或 `year:<YYYY>` |
| `BATCH_ALREADY_RESOLVED` | 批已处理过——无需重发 |
| `EXECUTION_ERROR` | 执行失败——已回滚，检查参数重试 |
| `POLICY_READONLY` | 只读模式——需切换配置（`readOnlyPolicy=false`） |
| `READ_TIMEOUT` | 宿主超时（120s）未收到响应——server 侧可能仍在执行，**勿盲目重发写命令**，先 `gcad_health` 查状态 |
| `WRITE_TIMEOUT` | 写超时，投递状态未知——同上，先查后决 |
| `CONNECT_TIMEOUT` | 管道连接超时（5s）——未投递无副作用，可安全重试 |
| `SERVER_BUSY` | 8 并发已满——稍后重试安全 |
| `INVALID_PARAMS` | 参数非法——按 schema 修正（注意点类参数是 `{"x":…,"y":…}` 对象，不是 4 个独立数字） |
| `UNKNOWN_COMMAND` | 命令名不存在——检查拼写（58 工具见上两表） |
| `POLICY_LISP_DENIED` | `run_lisp` 被安全策略硬拒——红线，不可绕过 |
| `POLICY_SENDCODE_DISABLED` | `send_code` 恒关——用结构化工具替代 |

## 首次连接：注册表自启动（浩辰无 SECURELOAD）

浩辰**没有** AutoCAD 的 `SECURELOAD` 受信任位置机制，走注册表 `Applications` 键自动加载。安装器写四腿键（按已安装版本各写一条，多版本并存互不覆盖）：

```
HKCU\Software\Gstarsoft\GstarCAD\R23\zh-CN\Applications\cad-mcp-gstarsoft
HKCU\Software\Gstarsoft\GstarCAD\R24\zh-CN\Applications\cad-mcp-gstarsoft
HKCU\Software\Gstarsoft\GstarCAD\R25\zh-CN\Applications\cad-mcp-gstarsoft
HKCU\Software\Gstarsoft\GstarCAD\R26\zh-CN\Applications\cad-mcp-gstarsoft
   LOADER      = <deploy>\<shell>\<shell>.dll   绝对路径
   MANAGED     = 1 (DWORD)                      托管插件，免“是否加载”提示
   DESCRIPTION = cad-mcp-for-gstarsoft AI bridge (<shell>)
```

**顺序要求**：先启动宿主让 server 首次运行（部署 deploy + 写键），再启动浩辰。反了的话浩辰按旧键加载，测的是旧东西。

## 排障：boot-gcad.log 六步探针判读

薄桥每一阶段都写 `%LOCALAPPDATA%\cad-mcp-diag\boot-gcad.log`（按 `pid=` 分段，累积追加）。**日志最后一条的位置就是崩溃/失败的位置**：

| 最后出现的标记 | 含义 | 处置 |
|---|---|---|
| 该 pid 无任何行 | 浩辰从未 `LoadFrom` 本 DLL | 查注册表键 + `Test-Path $LOADER`；可手工 `NETLOAD` 试加载 |
| `① module loaded` 后断 | 模块加载了但 `[ExtensionApplication]` 未被扫描到 | 壳与版本世系不匹配（2023 用 `gcad23`，2026 用 `gcad26`） |
| `② Initialize entered` 后断 | 崩在依赖自检之前 | 看 `⓪ u` / `⓪ b` 行 |
| `② b deps: … smoke=` 为异常 | 依赖自检主动拦下（**CAD 保持可用**） | 按 `bind[]` 里 `MISMATCH req= got=` 项定位；修法是删 `deploy` 整目录 + 重启宿主重建 |
| `② c DEPS BROKEN` | 自检失败、本次不装桥 | 同上；这是保 CAD 的正确降级 |
| 停在 `③ s stepN` | 崩在六步第 N 步 | 该步对应的 API（transport/commands/discovery） |
| `④ six-step done` | 六步全过 | 正常 |
| `⑤ Initialize OK` | **桥已在进程内服务** | 正常——能到这里说明依赖与六步全通 |
| `⑥ / ⑥b / ⑥c` | 正常卸载（关图/关 CAD） | 正常，不是崩溃 |

判据简化：**能看到 `⑤ Initialize OK` = 依赖没问题；能看到 `⑥c` = 不是崩溃**（崩溃是日志直接截断，没有 ⑥ 系列）。

查询命令（PowerShell）：

```powershell
$all = Get-Content "$env:LOCALAPPDATA\cad-mcp-diag\boot-gcad.log"
foreach ($p in ($all | Select-String 'pid=(\d+)' | ForEach-Object { $_.Matches[0].Groups[1].Value } | Select-Object -Unique)) {
  "===== pid=$p ====="; $all | Where-Object { $_ -match "pid=$p " } | Select-Object -Last 8
}
```

## 已知问题与自愈路径（v1.0 实测）

| 现象 | 根因 | 处置 |
|---|---|---|
| 2024/2025 一启动就闪退（2023 报错、2026 正常） | 历史缺陷 B-13/B-14：三壳共用扁平 deploy 目录，net8 版 `System.Text.Json.dll`(676,648) 覆盖 net48 版(644,888) | **v1.0.0 已修**：按壳隔离 `deploy\<shell>\`。旧版用户升级须**删 `deploy` 整目录**后重启宿主重建 |
| 2023 报 `TypeInitializationException: JsonSerializer` | 历史缺陷 B-15：net48 无 `bindingRedirect` 通道，`Unsafe` 引 4.0.4.1 而目录 6.0.0.0 | **v1.0.0 已修**：ModuleInitializer 装配 AssemblyResolve 接管；日志出现 `⓪ r RESOLVED` 即生效 |
| 桥在线、管道在，但 `gcad_health` 报 `TARGET_NOT_FOUND` | 历史缺陷 B-16：server 曾只认 env 推目录，env 缺失时扫到空目录 | **v1.0.0 已修**：家族根并集扫描 + `host` 硬甄别；无需手工填 env |
| 同版本双开（两个 2023） | 单实例守卫：第二实例静默跳过不提供服务 | 多图请在同一实例内切换标签页 |

## 安全边界

- 本工具设计为**本机单用户场景**：discovery/token 是本机进程间协作机制，非防恶意软件手段；不可信环境请勿使用
- 图纸数据全程不出本机（无远程服务调用）
- 写操作均有回滚保护；批量失败自动暂停等待决策，不会静默半途执行
- `run_lisp` / `send_code` 为硬红线，恒拒
- 本工具与浩辰软件无隶属或背书关系；**GStarCAD / 浩辰 CAD 是浩辰软件股份有限公司（Gstarsoft）的商标**。CAD-MCP 不由浩辰软件背书或赞助
