# 变更日志

CAD-MCP for GStarCAD 的所有显著变更。格式遵循
[Keep a Changelog](https://keepachangelog.com/) 与 [Semantic Versioning](https://semver.org/)。英文版：[docs/en/CHANGELOG.md](../en/CHANGELOG.md)

## [1.0.0] - 2026-12-08

首次公开发布。

### 新增

- **56 条 MCP 工具**，经命名管道薄桥驱动桌面浩辰 CAD：连接健康检查、实体查询与创建、两阶段批量编辑、缩放/视图控制、图层与块管理、设备清单提取等
- **三壳插件覆盖浩辰四个版本**——`gcad23`（2023，net48）、`gcad2425`（2024/2025，一壳服务双版本）、`gcad26`（2026，net8）；注册表加载，按版本族隔离（独立键，并存互不覆盖）
- **注册表自加载引导**——server 首启自动安装薄桥；手动脚本保留为排障兜底
- **两阶段批量协议 + 删除式回滚**——在浩辰事务模型上实现精确逐句柄撤销语义
- **DXF 别名归一**（`NsMapper`）——编译期别名表抹平浩辰与 AutoCAD 的 DXF 名称差异
- **结构化错误码**（20 码，见 `contract/error-codes.md`），逐工具带重试/语义提示
- 家族隔离与单实例守卫；`extract_device_list` 支持矩形窗选
- 平台差异文档（对照 AutoCAD）：WinForms.Timer 主线程消息泵调度、无 COM marshal、读写混合驱动

### 修复

- 在未安装浩辰的机器上，server 不再改动另一款 CAD 的设置：共用的 AutoCAD 家族引导链此前会向 Autodesk `ApplicationPlugins` 的 `TRUSTEDPATHS` 追加条目，尽管本包并不分发 AutoCAD 插件。现仅在包内确实带 acad bundle 时才处理受信任路径，与安装、自加载两步的既有守卫对齐（已补回归测试）

### 平台说明

- 适用浩辰 CAD 2023 / 2024 / 2025 / 2026（Windows）
- server 需 .NET 8 运行时；net48 壳自带依赖

### 链接

- 上游：https://github.com/woodystory/cad-mcp-for-gstarsoft
- 镜像：https://gitee.com/woodystory/cad-mcp-for-gstarsoft
- 姊妹项目（AutoCAD 版）：https://github.com/woodystory/cad-mcp-for-autocad
