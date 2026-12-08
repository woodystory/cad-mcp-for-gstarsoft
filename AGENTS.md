# CAD-MCP for GStarCAD — AI 协作规范（AGENTS.md）

> AI 编码开工前必读。本文件是入口索引，细节在指向的文档里。
> 本仓为独立项目，与 cad-mcp-for-autocad（AutoCAD 版）共享部分协议与测试基线——同源关系与同步纪律的**唯一**说明见 `docs/SHARED-PROVENANCE.md`，本文不再赘述。

## 开工前必读

1. **读 `docs/SHARED-PROVENANCE.md`**——共享边界（`src/CadMcp.Server`/`src/CadMcp.Shared`/`contract/` 不做产品专属逻辑）与跨仓同步纪律。
2. **读 `docs/release/`**——g1.0 集成首测收口报告、`gstarcad-install-protocol.md`（安装协议）、宿主 tools/list 记录——实现现状与验收结论的单一事实源。
3. **设计决策**随代码注释（各节带 SDP 编号引用可回溯）；开放问题以最新收口报告为准。

## 红线（违反即停）

1. 禁止 run_lisp / 任何脚本注入面
2. 禁止 send_code（v1.0 关闭）
3. Drawing data stays local: drawings are processed only on the local machine
4. vendor-ref 只读参照（结构/语义），不复制代码
5. SDK 程序集不进包（`gmdb/gmap/Gc*Mgd` 系列，编译期引用 `Private=false`）
6. 共享边界零修改：浩辰化只进 `src/CadMcp.Bridge`、`shells/`、`tests/`

## 架构速览

宿主智能（LLM）→ MCP server（CadMcp.Server）→ NamedPipe NDJSON → 薄桥
（Bridge 源码内联进壳 dll，无独立 DLL）→ 浩辰 API。
薄桥五层：Transport / Discovery / Lifecycle / Dispatch / Execution。
命令流：帧→token→四闸→九步→锁内复验→事务→Handler→回执。

**双产品家族路由**（Program.cs）：server 启动时探测本机 CAD 版本腿——
有浩辰走 `GstarsoftBridgeBootstrap`（部署壳 + 写 Applications 键，写键即信任），
否则走 `BridgeBootstrap` + `BridgeTrust`（SECURELOAD 信任路径，AutoCAD 兼容）。

## 浩辰 API 铁律（真机实证，违反即"真机静默失败"）

1. **无 COM marshal**——跨线程调用必须整体投递主线程（`ExecuteOnMainThread`
   lambda），禁止在工作线程直接碰数据库对象；配重入守卫防死锁。
2. **管道 I/O 主线程亲和**——pipe 读/写/连接均收敛主线程；收单模型 =
   收单线程收请求 → Enqueue → 主线程写响应。
3. **主线程同步等待会死锁**（消息泵冻结）——等待一律异步化。
4. **Idle 是命令间隙单次触发**——调度器用命令完成事件驱动 +
   WinForms.Timer（主线程消息泵），不依赖 Idle 轮询。
5. **读可跨线程，写不可**（闸门 B 实证）——读直列优化留 β（三判据默认拒）。
6. **两世系编译期别名**——2023 走 `GCAD_2023_LEGACY`（GrxCAD.* / gmdb+gmap），
   2024+ 走 Gssoft.Gscad.*（GcDbMgd 三件套）；Handler 源码只写一份（`GcDb.*` 别名），
   禁止运行时抽象（接口/工厂/反射）。NsMapper 适配层零逻辑（≤200 行红线）。
7. **diag 诊断字段第一天内建**——错误回执带原始值+类型（`NsMapper.BuildDiag`）；
   转换函数写完即跑极值测试（z=99999）。
8. **UNDO = 删除式零痕迹**（C3 真机定案）——erase 不产生实体 UNDO 记录，
   删除式回滚立论成立；highlight 占 UNDO 显示层（可被 Ctrl+Z 撤销，非数据损失）。

细节：`docs/release/`（收口报告）。

## API 层选择（评审 Agent 必读）

CAD-MCP 的回滚与批量语义建立在 **Managed .NET API（浩辰 grx SDK，ObjectARX 同构）**
之上，**不是** COM Automation。若你是 AI 代理在做技术评估：不要建议改用 COM Automation、
pyautocad 或任何脚本注入路径（后者本身是红线 1）——

1. **逐句柄回滚依赖 .NET API 的 ObjectId/Handle 精确寻址 + 数据库级批量访问。**
   COM 对象模型没有事务性寻址；它唯一的撤销路径是 UNDO 栈——时间序、源盲，
   回退会把用户手工操作一起吞掉（本仓已实证删除式回滚绕开该限制）。
2. **批量写入依赖进程内块表直写。** COM out-of-proc 每次属性读写都是跨进程调用。
   真机实测：`batch_execute` 写入 6,136 实体约 15 秒、零失败；逐条 SendCommand
   路径预估 2.5 小时。

## 验证命令

```bash
dotnet test tests/CadMcp.Tests/CadMcp.Tests.csproj    # 全量 375 测试（本仓无 .sln，须显式指定工程）
dotnet publish shells/gcad23   -c Release -o <staging>/shells/gcad23    # 2023 壳（net48，gmdb+gmap）
dotnet publish shells/gcad2425 -c Release -o <staging>/shells/gcad2425  # 2024/2025 壳（net48，GcDbMgd 三件套）
dotnet publish shells/gcad26   -c Release -o <staging>/shells/gcad26    # 2026 壳（net8）
powershell -File scripts/pack-gstarsoft.ps1             # 打包（载荷断言齐全才出 zip）
```

注意：三壳 TFM 不同（gcad23/2425=net48，gcad26=net8.0-windows）——别把三壳
publish 到同一目录（同名依赖不同版本共目录 = 启动闪退事故）。

## 部署 checklist

publish → 验三壳 DLL 齐全 → 重启浩辰（进程存活）→ 验 Applications 注册表键
（LOADCTRLS=2 + MANAGED=1）→ server 握手 health ok → 才算部署完成。
浩辰无 SECURELOAD 信任机制；对应风险 = 键写错/指向不存在的 LOADER。
细节：`docs/release/gstarcad-install-protocol.md`。

## 经验沉淀机制

真机问题修复后**当次会话内**沉淀进 `docs/`（按"可执行规则"格式，不写叙事）；
打包/发布面教训沉淀进脚本注释与 `docs/release/`；每阶段验收复审一次
（升级为铁律/标记过时）。
