using CadMcp.Server.Bootstrap;
using CadMcp.Server.Config;
using CadMcp.Server.Host;

// CAD-MCP server 入口（M5-W2 补——§9.1.0 点检暴露：M2 设计里 stdio 宿主拉起缺可执行入口）
// 用法：dotnet CadMcp.Server.dll [--transport stdio|http] [--config path]
// M5-#21：薄桥自检/安装/升级（同步——宿主 spawn 后握手前，<100ms 无感；失败降级存 LastResult 供 FailureMatrix 引用）
CadMcp.Server.Bootstrap.BridgeBootstrap.EnsureBridgeInstalled();
// M5-#21e：写 Applications 注册表（LOADCTRLS=2）——bundle autoload 在 AutoCAD 2025 上不可靠，靠这条真正拉起桥
CadMcp.Server.Bootstrap.BridgeBootstrap.EnsureAutoLoadRegistered();
// M5-#21b：AutoCAD 安全加载信任路径（SECURELOAD=1 时未签名 DLL 被静默拒绝——必须把 ApplicationPlugins 加入 TRUSTEDPATHS，
// 否则"文件装好了但桥从不加载"。仅 HKCU 追加，CAD 在跑时 Deferred）
CadMcp.Server.Bootstrap.BridgeTrust.EnsureTrusted();
var cfg = DwgMcpConfig.Load(args);
await McpServerHost.RunStdioAsync(cfg);
