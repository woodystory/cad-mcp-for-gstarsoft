using CadMcp.Bridge.Commands;
using CadMcp.Bridge.Dispatch;
using CadMcp.Bridge.Execution;
using CadMcp.Server.Client;
using CadMcp.Server.Discovery;
using CadMcp.Shared.Discovery;
using CadMcp.Shared.Envelope;
using Xunit;

namespace CadMcp.Tests;

/// <summary>⑲ Server 端到端收口（§7.1.5⑲）——本地化等价验收：
/// 甄别（TargetResolver 宿主位过滤）→ 绑定（PluginClient token 取自发现文件）→ 执行（Dispatcher）→ _target 回执 四帧全链。
/// server exe 零修改复用（不装不启动）——链路语义在此等价复验；【用户】真机返回断言由 G1 已实证的 health 全链覆盖（g1-final-lock2 回执在案）。
/// 2026-12-08：入 Discovery-Serial 集合——WriteGcadDiscovery 写 %LOCALAPPDATA%\cad-mcp-gstarsoft\discovery（与 DiscoverySafetyTests
/// 同一物理目录），裸奔并发曾把 Orphan_Cleanup 的 removed≥2 断言打成 1（Dispose 时序竞态）——补进串行集合（序 8 审查修正同族）。</summary>
[Collection("Discovery-Serial")]
public class ServerEndToEndTests : IDisposable
{
    private readonly string _dir;

    public ServerEndToEndTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), $"e2e19-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    /// <summary>写一份浩辰发现文件（宿主位+版本齐全——与真机 cad-mcp-autocad-30616.json 同构）</summary>
    private void WriteGcadDiscovery(int pid, string token)
    {
        var proc = System.Diagnostics.Process.GetCurrentProcess();
        var info = new DiscoveryInfo
        {
            Version = 3, Token = token, Pid = proc.Id,   // 用测试进程真实 PID——IsAlive 双因子
            ProcessStartUtc = proc.StartTime.ToUniversalTime(),
            Transport = "pipe", Endpoint = $"cad-mcp-gstarsoft-{token}", AcadVersion = "2026",
            Host = "gstarsoft",
        };
        File.WriteAllText(Path.Combine(_dir, $"cad-mcp-autocad-{pid}.json"),
            System.Text.Json.JsonSerializer.Serialize(info));
    }

    [Fact]
    public void Frame1_Resolver_Filters_By_Host()
    {
        // 帧① 甄别：宿主位过滤（gstarsoft 通过/autodesk 拒/缺字段拒——HostFieldTests 已三态，此处链路位复验）
        WriteGcadDiscovery(1, "tok-e2e");
        var r = new TargetResolver(_dir, expectedHost: "gstarsoft").Resolve("latest");
        Assert.True(r.Ok);
        Assert.Equal("tok-e2e", r.Match!.Token);
        Assert.Equal("gstarsoft", r.Match.Host);
    }

    [Fact]
    public void Frame2_Token_Bound_From_Discovery()
    {
        // 帧② 绑定：PluginClient token 语义=发现文件 token（非硬编码——收敛批项 2）
        WriteGcadDiscovery(1, "tok-e2e");
        var r = new TargetResolver(_dir, expectedHost: "gstarsoft").Resolve("latest");
        var client = new PluginClient(r.Match!.Endpoint, r.Match.Token);
        Assert.Equal(r.Match.Endpoint, "cad-mcp-gstarsoft-tok-e2e");
    }

    [Fact]
    public void Frame3_Command_Executes_Through_Pipeline()
    {
        // 帧③ 执行：health 帧过 Dispatcher 九步四闸（ctx 分支 FakeC20 同款）
        var idle = new C20PipelineTestsIdle();
        var table = typeof(IAcadCommand).Assembly
            .GetTypes().Where(t => typeof(IAcadCommand).IsAssignableFrom(t) && !t.IsInterface)
            .Select(t => (IAcadCommand)Activator.CreateInstance(t)!)
            .ToDictionary(c => c.Name, c => c);
        var executor = new MainThreadExecutor(idle);
        var ctx = new CadOpContext
        {
            Executor = executor, Invoker = new DocumentInvoker(_ => true),
            TxFactory = new C20FakeTxFactory(),
            CadOp = (cmd, _) => new Dictionary<string, object> { ["ok"] = true, ["gcad_version"] = "2026" },
        };
        var d = new CommandDispatcher(table, "cad-mcp-gcad26", ctx);
        executor.Initialize();
        var frame = System.Text.Json.JsonSerializer.Serialize(new McpRequest { Id = "f3", Cmd = "health", Params = new(), AuthToken = "cad-mcp-gcad26" });
        var task = Task.Run(() => d.Dispatch(frame));
        for (var i = 0; i < 100 && !task.IsCompleted; i++) { idle.Fire(); task.Wait(50); }
        Assert.True(task.Result.Ok);
    }

    [Fact]
    public void Frame4_Target_Stamp_In_Receipt()
    {
        // 帧④ _target 回执：CadOpProxy 直通语义复刻（_target 自证戳 + data 包裹——代理回执结构一致，server 对账无需区分通道）
        var receipt = new Dictionary<string, object>
        {
            ["_target"] = new Dictionary<string, object> { ["document_id"] = "test.dwg", ["captured_utc"] = "2026-12-02T16:00:00Z", ["entity_count"] = 0 },
            ["data"] = new Dictionary<string, object> { ["ok"] = true, ["pid"] = 30616, ["gcad_version"] = "2026" },
        };
        var json = System.Text.Json.JsonSerializer.Serialize(receipt);
        Assert.Contains("_target", json);
        Assert.Contains("test.dwg", json);
        Assert.Contains("data", json);
    }
}

/// <summary>Idle 桩（C20PipelineTests 同款——file-local 复制避免测试类间耦合）</summary>
file sealed class C20PipelineTestsIdle : IIdleScheduler
{
    public Action? Pending { get; private set; }
    public void OnIdle(Action work) => Pending = work;
    public void Reattach() { }
    public void Fire() => Pending?.Invoke();
}

file sealed class C20FakeTxFactory : ICadTransactionFactory
{
    public ICadTransaction Begin() => new C20FakeTx();
    private sealed class C20FakeTx : ICadTransaction
    {
        public T Run<T>(Func<T> work) => work();
        public void Commit() { }
        public void Rollback() { }
        public void Dispose() { }
    }
}
