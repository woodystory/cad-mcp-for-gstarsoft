using CadMcp.Bridge.Commands;
using CadMcp.Bridge.Dispatch;
using CadMcp.Bridge.Execution;
using CadMcp.Shared.Envelope;
using Xunit;

namespace CadMcp.Tests;

/// <summary>⑮ B 族 Handler 验收（§7.1.4⑮ / 序 20）——§6.2 B 族候选 21 条模拟管道逐条：
/// 写语义桩（create 系返回 handle / 修改系返回 count / 组文档系返回状态）+ 写命令 target 真实 PID 注入
/// + schema 必填参数逐命令对齐。⑭ C20 同构策略。
/// 【用户】§6.4① 正确性断言 = 真机项（19c 集成首测/G3.3）。</summary>
public class BFamilyPipelineTests
{
    private sealed class InlineIdle : IIdleScheduler
    {
        public Action? Pending { get; private set; }
        public void OnIdle(Action work) => Pending = work;
        public void Reattach() { }
        public void Fire() => Pending?.Invoke();
    }

    /// <summary>FakeB：B 族 21 条写语义桩（§6.2 候选清单序）</summary>
    private sealed class FakeB
    {
        public int HandleSeq = 0x100;
        public object Execute(string cmd, Dictionary<string, object> p) => cmd switch
        {
            "select_by_filter" => new Dictionary<string, object> { ["selected"] = 3, ["handles"] = new List<string> { "2A001" } },
            "create_line" => Handle($"Line@({P(p, "p1")})-({P(p, "p2")})"),
            "create_circle" => Handle($"Circle r={Num(p, "radius")}"),
            "create_arc" => Handle("Arc"),
            "create_polyline" => Handle("Polyline"),
            "create_spline" => Handle("Spline"),
            "create_ellipse" => Handle("Ellipse"),
            "create_hatch" => Handle($"Hatch:{Str(p, "pattern")}"),
            "create_text" => Handle($"Text:{Str(p, "text")}"),
            "create_dimension" => Handle("Dimension"),
            "create_block" => new Dictionary<string, object> { ["block_name"] = Str(p, "name"), ["handle"] = Next() },
            "insert_block" => Handle($"BlockRef:{Str(p, "name")}"),
            "block_intersect" => new Dictionary<string, object> { ["refs_found"] = 0 },
            "set_layer_props" => new Dictionary<string, object> { ["layer"] = Str(p, "name"), ["updated"] = true },
            "modify_entity" => new Dictionary<string, object> { ["handle"] = Str(p, "handle"), ["modified"] = true },
            "write_xdata" => new Dictionary<string, object> { ["handle"] = Str(p, "handle"), ["written"] = true },
            "add_group" => new Dictionary<string, object> { ["group"] = Str(p, "name"), ["created"] = true },
            "delete_group" => new Dictionary<string, object> { ["group"] = Str(p, "name"), ["deleted"] = true },
            "create_dwg" or "create_dwg2" => new Dictionary<string, object> { ["created"] = true, ["path"] = Str(p, "path") },
            "set_entity_visibility" => new Dictionary<string, object> { ["count"] = 1, ["visible"] = true },
            "_target_stamp" => new Dictionary<string, object> { ["document_id"] = "b.dwg", ["entity_count"] = 0 },
            _ => throw new InvalidOperationException($"FakeB 未桩化: {cmd}"),
        };
        private string Next() => $"2A{HandleSeq++:X3}";
        private Dictionary<string, object> Handle(string what) => new() { ["handle"] = Next(), ["entity"] = what.Split('@')[0].Split(':')[0] };
        private static string Str(Dictionary<string, object> p, string k) => p.TryGetValue(k, out var v) ? v?.ToString() ?? "" : "";
        private static string Num(Dictionary<string, object> p, string k) => p.TryGetValue(k, out var v) ? v?.ToString() ?? "" : "";
        private static string P(Dictionary<string, object> p, string k) => p.TryGetValue(k, out var v) ? v?.ToString() ?? "" : "";
    }

    private static (CommandDispatcher d, InlineIdle idle) Build()
    {
        var idle = new InlineIdle();
        var cad = new FakeB();
        var table = typeof(IAcadCommand).Assembly
            .GetTypes().Where(t => typeof(IAcadCommand).IsAssignableFrom(t) && !t.IsInterface)
            .Select(t => (IAcadCommand)Activator.CreateInstance(t)!)
            .ToDictionary(c => c.Name, c => c);
        var executor = new MainThreadExecutor(idle);
        var invoker = new DocumentInvoker(() => true);
        var ctx = new CadOpContext { Executor = executor, Invoker = invoker, TxFactory = new BFakeTxFactory(), CadOp = (cmd, p) => cad.Execute(cmd, p) };
        var d = new CommandDispatcher(table, "tok-b21", ctx);
        executor.Initialize();
        return (d, idle);
    }

    /// <summary>写命令 target 注入（Revalidate 活性校验——真实测试进程 PID）</summary>
    private static readonly string[] WriteCommands =
    {
        "select_by_filter", "create_line", "create_circle", "create_arc", "create_polyline", "create_spline",
        "create_ellipse", "create_hatch", "create_text", "create_dimension", "create_block", "insert_block",
        "block_intersect", "set_layer_props", "modify_entity", "write_xdata", "add_group", "delete_group",
        "create_dwg", "create_dwg2", "set_entity_visibility",
    };

    private static McpResponse Dispatch(CommandDispatcher d, InlineIdle idle, string id, string cmd, Dictionary<string, object>? ps)
    {
        var req = new McpRequest { Id = id, Cmd = cmd, Params = ps, AuthToken = "tok-b21" };
        if (WriteCommands.Contains(cmd))
            req.Target = new TargetContext { Pid = System.Diagnostics.Process.GetCurrentProcess().Id, DocumentId = "b.dwg", SelectionConfirmed = true };
        var frame = System.Text.Json.JsonSerializer.Serialize(req);
        var task = Task.Run(() => d.Dispatch(frame));
        for (var i = 0; i < 100 && !task.IsCompleted; i++) { idle.Fire(); task.Wait(50); }
        return task.Result;
    }

    private static object El(Dictionary<string, object> o) => System.Text.Json.JsonSerializer.SerializeToElement(o);
    private static object El<T>(T anon) => System.Text.Json.JsonSerializer.SerializeToElement(anon);   // 匿名对象重载
    private static object S(string v) => System.Text.Json.JsonSerializer.SerializeToElement(v);
    private static object N(double v) => System.Text.Json.JsonSerializer.SerializeToElement(v);
    private static object Arr(string[] v) => System.Text.Json.JsonSerializer.SerializeToElement(v);

    /// <summary>21 条候选 × schema 必填参数（SchemaValidator 逐命令对齐——⑭ 教训复用）</summary>
    public static readonly TheoryData<string, Dictionary<string, object>> B21 = new()
    {
        { "select_by_filter", new() { ["filter"] = El(new Dictionary<string, object> { ["layer"] = "0" }) } },
        { "create_line", new() { ["p1"] = El(new { x = 0.0, y = 0.0 }), ["p2"] = El(new { x = 10.0, y = 10.0 }) } },
        { "create_circle", new() { ["center"] = El(new { x = 5.0, y = 5.0 }), ["radius"] = N(3.0) } },
        { "create_arc", new() { ["center"] = El(new { x = 0.0, y = 0.0 }), ["radius"] = N(5.0), ["start_angle"] = N(0), ["end_angle"] = N(1.57) } },
        { "create_polyline", new() { ["points"] = Arr(new[] { "0,0", "10,0", "10,10" }) } },
        { "create_spline", new() { ["points"] = Arr(new[] { "0,0", "5,5", "10,0" }) } },
        { "create_ellipse", new() { ["center"] = El(new { x = 0.0, y = 0.0 }), ["major"] = N(10.0), ["minor"] = N(5.0) } },
        { "create_hatch", new() { ["pattern"] = S("SOLID"), ["boundary_handle"] = S("2A100") } },
        { "create_text", new() { ["text"] = S("probe"), ["position"] = El(new { x = 0.0, y = 0.0 }) } },
        { "create_dimension", new() { ["p1"] = El(new { x = 0.0, y = 0.0 }), ["p2"] = El(new { x = 10.0, y = 0.0 }), ["dim_line_pos"] = El(new { x = 5.0, y = -2.0 }) } },
        { "create_block", new() { ["name"] = S("BLK1"), ["entities"] = Arr(new[] { "2A100" }) } },
        { "insert_block", new() { ["name"] = S("BLK1"), ["position"] = El(new { x = 5.0, y = 5.0 }) } },
        { "block_intersect", new() { ["block_name"] = S("BLK1"), ["target"] = El(new { x = 0.0, y = 0.0 }) } },
        { "set_layer_props", new() { ["name"] = S("L1"), ["color"] = N(1) } },
        { "modify_entity", new() { ["handle"] = S("2A100"), ["props"] = El(new Dictionary<string, object> { ["layer"] = "L1" }) } },
        { "write_xdata", new() { ["handle"] = S("2A100"), ["app"] = S("TEST"), ["data"] = Arr(new[] { "1001:probe" }) } },
        { "add_group", new() { ["name"] = S("G1"), ["handles"] = Arr(new[] { "2A100" }) } },
        { "delete_group", new() { ["name"] = S("G1") } },
        { "create_dwg", new() { ["path"] = S("C:\\t\\new.dwg") } },
        { "create_dwg2", new() { ["path"] = S("C:\\t\\new2.dwg"), ["template"] = S("acad.dwt") } },
        { "set_entity_visibility", new() { ["handles"] = Arr(new[] { "2A100" }), ["visible"] = System.Text.Json.JsonSerializer.SerializeToElement(true) } },
    };

    [Theory]
    [MemberData(nameof(B21))]
    public void B21_Each_Passes_Pipeline(string cmd, Dictionary<string, object> ps)
    {
        var (d, idle) = Build();
        var resp = Dispatch(d, idle, "b21-" + cmd, cmd, ps);
        Assert.True(resp.Ok, $"{cmd} 应过模拟管道——实际 {(resp.Error is null ? "?" : resp.Error.Code + ":" + resp.Error.Message)}");
        Assert.NotNull(resp.Result);
    }

    [Fact]
    public void Create_Line_Returns_Handle_Structure()
    {
        // §6.4① 命令维前置：create_line 回执含 handle（真机正确性断言=19c）
        var (d, idle) = Build();
        var resp = Dispatch(d, idle, "b21-cl", "create_line",
            new() { ["p1"] = El(new { x = 0.0, y = 0.0 }), ["p2"] = El(new { x = 1.0, y = 1.0 }) });
        Assert.True(resp.Ok);
        var json = System.Text.Json.JsonSerializer.Serialize(resp.Result);
        Assert.Contains("handle", json);
    }

    [Fact]
    public void Write_Without_Target_Rejected_TARGET_UNCONFIRMED()
    {
        // 语义守护：写命令缺 target → TARGET_UNCONFIRMED（⑨ 锁外 preflight——B 族全族适用）
        // 直发帧（不经 Dispatch 包装的 target 注入路径）
        var (d, idle) = Build();
        var req = new McpRequest { Id = "b21-notarget", Cmd = "create_line", AuthToken = "tok-b21", Params = new() { ["p1"] = El(new { x = 0.0, y = 0.0 }), ["p2"] = El(new { x = 1.0, y = 1.0 }) } };   // 无 Target
        var frame = System.Text.Json.JsonSerializer.Serialize(req);
        var task = Task.Run(() => d.Dispatch(frame));
        for (var i = 0; i < 100 && !task.IsCompleted; i++) { idle.Fire(); task.Wait(50); }
        Assert.False(task.Result.Ok);
        Assert.Equal("TARGET_UNCONFIRMED", task.Result.Error!.Code);
    }
}

file sealed class BFakeTxFactory : ICadTransactionFactory
{
    public ICadTransaction Begin() => new BFakeTx();
    private sealed class BFakeTx : ICadTransaction
    {
        public T Run<T>(Func<T> work) => work();
        public void Commit() { }
        public void Rollback() { }
        public void Dispose() { }
    }
}
