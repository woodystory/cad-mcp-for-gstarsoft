# SHARED-PROVENANCE 溯源文件

> **纪律（§4.5-B 修订定案 · 2026-12-02 用户拍板）**：本仓的 Server/Shared/contract/Bridge 源码**完整复制自 acad 仓 v1.0.0 基线**，两仓互不干扰。本文件记录复制来源与同步策略——**每次从 acad 侧 cherry-pick 变更后必须更新本文件**。

## 复制基线

| 项 | 值 |
|---|---|
| 源仓库 | github.com/woodystory/cad-mcp-for-autocad（public，GStarCAD-MCP 同源姊妹仓） |
| 源基线 | **tag `v1.0.0`（commit a7205ce9849704bb1fd4ef208f970af9b3d1d066）** |
| 复制日期 | 2026-12-02 |
| 复制内容 | `src/CadMcp.Server`（全部）/ `src/CadMcp.Shared`（全部）/ `src/CadMcp.Bridge`（全部——浩辰三分叉改造在本地进行）/ `contract/`（三件）/ `src/tests/CadMcp.Tests`（一致性五测试） |
| 拷贝后差异确认 | 源基线 HEAD（0546e9c，12-01 glama.json）与 v1.0.0 tag 在 src/ + contract/ 范围 **diff 为空**——拷贝内容 = v1.0.0 交付物，无漂移 |

## 目录对应

| gcad 侧路径 | 源（acad 仓 v1.0.0） | 浩辰改造 |
|---|---|---|
| src/CadMcp.Server/ | src/CadMcp.Server/ | **零修改**（§4.5-A） |
| src/CadMcp.Shared/ | src/CadMcp.Shared/ | **零修改**（§4.5-A） |
| src/CadMcp.Bridge/Execution/ | 同名 | ★ 调度器浩辰实现（CommandCompletionDriver）+ ReadBypass 接口 |
| src/CadMcp.Bridge/Transport/ | 同名 | 响应写加一跳（主线程收敛——P6） |
| src/CadMcp.Bridge/Dispatch/ | 同名 | 两阶段协议位挂载 |
| src/CadMcp.Bridge/Batch/ | 同名 | 循环自驱动 + 删除式回退 |
| src/CadMcp.Bridge/Commands/ | 同名 | ★ 浩辰 Handler + NsMapper 适配层 |
| src/CadMcp.Bridge/Discovery/ | 同名 | ★ 宿主标识位字段 |
| contract/ | contract/ | 协议文本加宿主位说明 |
| src/tests/CadMcp.Tests/ | src/tests/CadMcp.Tests/ | 参数化（池数字/前缀注入 gcad 期望清单） |

## 同步策略

- **漂移哨兵**：一致性五测试对 acad/gcad 两侧各自跑——任一侧契约漂移必红（§4.6-D）；
- **同步动作**：acad 侧契约 bump 版本号后，**人工 cherry-pick** 变更到本仓 → 跑 gcad 侧一致性测试 → 更新本表"复制基线"行；
- **禁止**：反向同步（gcad 侧改动回写 acad 仓）——两仓独立演化，浩辰专属改动只进本仓。

## 变更记录

| 日期 | 动作 | 源 commit |
|---|---|---|
| 2026-12-02 | 首次复制（v1.0.0 基线，147+3 文件） | a7205ce |
| 2026-12-08 | 登记既有差异：`Shared/Envelope/SchemaValidator.cs` 带 `with_attributes`+`highlight` 两 Optional 参数（g1.0 真机验证期 gcad 侧新增，非 acad 复制内容）——"零修改"表述以此为准修正；待 acad 侧对应字段回灌后归一对齐 | — |
| 2026-12-11 | **归一对齐达成（acad 侧 #52 回灌完成，acad commit 52caa97）**：acad 仓已落地 `with_attributes`+`highlight` 两 Optional（SchemaValidator 同行）+ `Shared/Entities/EntityTypeName.cs`+`Shared/Geometry/FrameRect.cs` 单源同构照搬 + 三壳接线（B1 block_name/B2a frame_filter 消费）——两仓该四文件语义级一致（注释语境差异：acad 侧标注 acad #52 回灌/三壳=acad25/26/27）。注意方向：本次是 **gcad→acad 回灌**（反向），依纪律不回写本仓代码；本行仅登记归一状态 | — |
