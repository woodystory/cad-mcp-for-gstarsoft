# 测试（TESTING）

> CAD-MCP for GStarCAD 内置 **377 条 xUnit 自动化测试**，覆盖全链路：envelope
> 契约、四道派发闸、批量编排与删除式回滚、宿主甄别过滤、端到端流程（对模拟薄桥）。
> 英文版：[docs/en/TESTING.md](../en/TESTING.md)

## 跑测试

**无需安装浩辰 CAD**——套件内置薄桥模拟，任何装有 .NET SDK 的机器可跑全套：

```bash
dotnet test tests/CadMcp.Tests/CadMcp.Tests.csproj
```

## 前置条件

- .NET SDK 8.0+（测试工程 net8.0）
- 编译三壳另需浩辰 SDK（2023/2024/2026），经 `GCAD_SDK_2023/2024/2026` 环境变量或 gitignored 的 `Directory.Build.props.user` 配置。**测试套件不依赖 SDK**。

## 测试工程

| 工程 | 内容 |
|---|---|
| `tests/CadMcp.Tests/` | 全套：契约/envelope 校验、派发闸、批量回滚、传输、Bootstrap、discovery 安全、平台探测 |

## 测试夹具（fixtures）

图纸类夹具（`.dwg`/`.dxf` 测试图）**不随仓库分发**——见 `tests/fixtures/README.md`。需要真图的测试在夹具缺失时自动跳过（`EnvelopeRoundTripTests`），干净 clone 上套件保持全绿。

## 已知盲区（自动化套件不覆盖）

- **真机行为**：真浩辰消息泵派发的命令完成时序、真实 UNDO 栈语义、注册表加载信任/截图流程——由手动真机验证清单覆盖，不在 xUnit 内
- **VM 矩阵安装实测**：各宿主装通率记录于发布说明，不做 CI 断言
- **长批量会话内存画像**：人工抽查

## 约定

- 每个缺陷修复同一 commit 带回归测试
- 线协议变更须双侧绿（server + 模拟薄桥）才可合入——跨仓契约纪律见 `docs/SHARED-PROVENANCE.md`
