# 商标合规说明（2026-12-06）

> 英文版：[docs/en/TRADEMARK-NOTES.md](../en/TRADEMARK-NOTES.md)

## 结论
**不使用浩辰软件（Gstarsoft）任何 Logo/产品图标——`icon.png` 为原创几何图案（MCP 插头 + 绘图网格），无浩辰品牌元素。**

## 浩辰商标与命名

1. **Logo/产品图标**：不使用，也不做视觉仿制 ✓
2. **文字引用**：采用 referential phrase（`for` / `compatible with`）形式——名称为 `CAD-MCP for GStarCAD`，自有产品名 `CAD-MCP` 在前、引用短语在后 ✓
3. **命名规则**：不得把商标并入产品名（如 `GStarCAD-MCP` 不可）✓
4. **商标脚注（已写入 SKILL.md 安全边界节）**：
   > "GStarCAD / 浩辰 CAD is a trademark of Gstarsoft Co., Ltd. CAD-MCP is not affiliated with, endorsed, or sponsored by Gstarsoft."
5. **DWG 引用**：可作文件格式引用（"works with DWG files"）；DWG 为 AutoCAD 原生格式、Autodesk 商标，本包不宣称对 DWG 格式的任何权利

## 开发与分发行为

### 浩辰 SDK 授权依据（2026-12-07 官方渠道查证）

1. **开发授权**：浩辰官网开发者页（gstarcad.com/developer）明文"共建可持续的、开放共赢的合作生态"——SDK 免费公开下载（gstarcad.com/developer，含 .NET 示例），个人开发者受官方支持渠道认可（support_dev@gstarcad.com）。
2. **分发授权**：国际站开发者页（gstarcad.net/developer）明文邀请第三方应用经官方渠道分发——"Add your applications to our website and application store"（应用商店）+ "Promote via global network of authorized distributors"（授权经销网络）。
3. **合规边界**：浩辰 EULA 禁止再分发的对象是**软件本体与文档**，不含自研插件；本包零浩辰 DLL（SDK 引用 `Private=false`，编译期引用不随包）——运行时依赖用户本机正版浩辰，不绕过任何许可。

| 行为 | 依据 | 判定 |
|------|------|------|
| 使用浩辰公开 .NET SDK（grx SDK）开发插件 | SDK 免费公开下载 + 官方生态页明文邀请（依据 1） | ✅ |
| 发布产物**不含任何浩辰 DLL** | 三壳全部引用 `Private=false`，包内只有自研壳 + 通用 NuGet 依赖（依据 3） | ✅ |
| 分发给持有正版浩辰的用户 | 插件运行时依赖用户本机已安装的正版浩辰 | ✅ |
| 经任意 MCP 宿主渠道分发 | 官方应用商店/经销网络邀请在先，自主分发合规（依据 2） | ✅ |

### 关键差异（与 acad 版对照）

- acad 侧合规要点之一是「不得再分发 Autodesk API 库文件（acmgd/acdbmgd/accoremgd）」——浩辰侧同理：`gmdb/gmap/Gc*Mgd` 系列 SDK 程序集**不进包**，仅在编译期引用（`Private=false`）
- 浩辰**没有** AutoCAD 的 `SECURELOAD` 受信任位置机制，插件加载走注册表 `Applications` 键（`MANAGED=1`），因此不存在「未签名 DLL 被静默拒绝」这一类问题；对应风险改为「键写错/指向不存在的 LOADER」

### 遗留注意项

- 插件**运行时**依赖用户本机已安装的正版浩辰——不存在"绕过浩辰许可"的问题 ✓
- 若未来做**收费/商业许可**，建议复核浩辰当期开发者条款（条款会随版本更新）
