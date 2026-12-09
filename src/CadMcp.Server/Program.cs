using CadMcp.Server.Bootstrap;
using CadMcp.Server.Config;
using CadMcp.Server.Host;

// CAD-MCP server 入口（M5-W2 补——§9.1.0 点检暴露：M2 设计里 stdio 宿主拉起缺可执行入口）
// 用法：dotnet CadMcp.Server.dll [--transport stdio|http] [--config path]
// §9.1.0 P-01 通用场景（2026-12-03 拍板）：双产品家族路由——本机有浩辰走 GstarsoftBridgeBootstrap
// （检测版本腿→部署壳 DLL→写 Applications 键，用户只做"解压+注册"），否则走 acad Bootstrap 链。
// g20 守卫（2026-12-09）：Bootstrap 全链依赖 Windows 注册表/文件系统——Linux（Glama 容器）下
// DetectLegs() 抛 PlatformNotSupportedException→进程死→内省 0 工具→条目恒 cannot be deployed。
// Windows 分支原样包裹；非 Windows 跳过 Bootstrap 直接起 stdio server（容器内省 56 工具的前提）。
if (OperatingSystem.IsWindows())
{
    var gstarsoftLegs = GstarsoftBridgeBootstrap.DetectLegs();
    if (gstarsoftLegs.Count > 0)
    {
        // 浩辰家族：自动装薄桥（版本腿检测→部署→写键）+ 信任 no-op（seq23：写键即信任）
        GstarsoftBridgeBootstrap.EnsureInstalled();
        GstarsoftBridgeBootstrap.EnsureTrustedGcad();
    }
    else
    {
        // acad 家族：薄桥自检/安装/升级（同步——宿主 spawn 后握手前，<100ms 无感；失败降级存 LastResult 供 FailureMatrix 引用）
        CadMcp.Server.Bootstrap.BridgeBootstrap.EnsureBridgeInstalled();
        // M5-#21e：写 Applications 注册表（LOADCTRLS=2）——bundle autoload 在 AutoCAD 2025 上不可靠，靠这条真正拉起桥
        CadMcp.Server.Bootstrap.BridgeBootstrap.EnsureAutoLoadRegistered();
        // M5-#21b：AutoCAD 安全加载信任路径（SECURELOAD=1 时未签名 DLL 被静默拒绝——必须把 ApplicationPlugins 加入 TRUSTEDPATHS，
        // 否则"文件装好了但桥从不加载"。仅 HKCU 追加，CAD 在跑时 Deferred）
        CadMcp.Server.Bootstrap.BridgeTrust.EnsureTrusted();
    }
}
var cfg = DwgMcpConfig.Load(args);
await McpServerHost.RunStdioAsync(cfg);
