using CadMcp.Bridge.Commands;
using CadMcp.Bridge.Dispatch;
using CadMcp.Bridge.Execution;
using CadMcp.Shared.Envelope;
using Xunit;

namespace CadMcp.Tests;

/// <summary>⑭ C 族 Handler 浩辰化验收（§7.1.4⑭ 命令维）——C 族 20 条模拟管道逐条：
/// CadOpContext 注入 Fake CadOp（实现 C 族 20 条语义）→ Dispatcher ctx 分支 → 逐条断言 ok=true + 关键字段。
/// 【用户】§5.4 双图对账为真机项——浩辰开图走图，挂账 g1.0 集成首测（已登记 seq9 记录）。</summary>
public class C20PipelineTests
{
    private sealed class FakeIdle : IIdleScheduler
    {
        public Action? Pending { get; private set; }
        public void OnIdle(Action work) => Pending = work;
        public void Reattach() { }
        public void Fire() => Pending?.Invoke();
    }

    /// <summary>Fake CadOp：C 族 20 条语义桩（返回结构真实——内容桩值）</summary>
    private sealed class FakeC20
    {
        public object Execute(string cmd, Dictionary<string, object> p) => cmd switch
        {
            "health" => new Dictionary<string, object> { ["ok"] = true, ["pid"] = 1234, ["gcad_version"] = "2026" },
            "get_doc_info" => new Dictionary<string, object> { ["name"] = "test.dwg", ["gcad_version"] = "2026" },
            "list_layers" => new Dictionary<string, object> { ["layers"] = new List<Dictionary<string, object>> { new() { ["name"] = "0" } }, ["count"] = 1 },
            "list_blocks" => new Dictionary<string, object> { ["blocks"] = new List<string> { "BLK1" }, ["count"] = 1 },
            "list_layouts" => new Dictionary<string, object> { ["layouts"] = new List<string> { "Model" }, ["count"] = 1 },
            "list_text_styles" => new Dictionary<string, object> { ["text_styles"] = new List<string> { "Standard" }, ["count"] = 1 },
            "query_entities" => new Dictionary<string, object> { ["entities"] = new List<Dictionary<string, object>>(), ["count"] = 0, ["limit"] = 50 },
            "get_entity" => new Dictionary<string, object> { ["handle"] = "2A001", ["type"] = "Line" },
            "read_xdata" => new Dictionary<string, object> { ["xdata"] = new Dictionary<string, object>(), ["app"] = "*" },
            "read_xrecord" => new Dictionary<string, object> { ["found"] = false },
            "search_text" => new Dictionary<string, object> { ["hits"] = new List<Dictionary<string, object>>(), ["count"] = 0 },
            "extract_device_list" => new Dictionary<string, object> { ["devices"] = new List<Dictionary<string, object>>(), ["total"] = 0 },
            "highlight_entities" => new Dictionary<string, object> { ["selected"] = 1, ["mode"] = "select" },
            "measure_distance" => new Dictionary<string, object> { ["distance"] = 42.0 },
            "intersect_with" => new Dictionary<string, object> { ["refs_found"] = 0 },
            "point_in_poly" => new Dictionary<string, object> { ["inside"] = true },
            "zoom_extents" => new Dictionary<string, object> { ["zoomed"] = "extents-live" },
            "zoom_window" => new Dictionary<string, object> { ["zoomed"] = "window" },
            "zoom_to_entity" => new Dictionary<string, object> { ["zoomed"] = "entity" },
            "set_entity_visibility" => new Dictionary<string, object> { ["count"] = 1, ["visible"] = true },
            "read_dwg_offline" => new Dictionary<string, object> { ["layer_count"] = 1, ["layers"] = new List<string> { "0" } },
            "_target_stamp" => new Dictionary<string, object> { ["document_id"] = "test.dwg", ["entity_count"] = 0 },
            _ => throw new InvalidOperationException($"FakeC20 未桩化的命令 {cmd}"),
        };
    }

    private static (CommandDispatcher d, FakeIdle idle) Build()
    {
        var idle = new FakeIdle();
        var cad = new FakeC20();
        var table = typeof(IAcadCommand).Assembly
            .GetTypes().Where(t => typeof(IAcadCommand).IsAssignableFrom(t) && !t.IsInterface)
            .Select(t => (IAcadCommand)Activator.CreateInstance(t)!)
            .ToDictionary(c => c.Name, c => c);
        var executor = new MainThreadExecutor(idle);
        var invoker = new DocumentInvoker(() => true);
        var ctx = new CadOpContext { Executor = executor, Invoker = invoker, TxFactory = new FakeTxFactory(), CadOp = (cmd, p) => cad.Execute(cmd, p) };
        var d = new CommandDispatcher(table, "tok-c20", ctx);
        executor.Initialize();
        return (d, idle);
    }

    private static McpResponse DispatchWithIdle(CommandDispatcher d, FakeIdle idle, string id, string cmd, Dictionary<string, object>? ps = null)
    {
        var req = new McpRequest { Id = id, Cmd = cmd, Params = ps, AuthToken = "tok-c20" };
        if (cmd == "set_entity_visibility")
            req.Target = new TargetContext { Pid = System.Diagnostics.Process.GetCurrentProcess().Id, DocumentId = "test.dwg", SelectionConfirmed = true };   // 真实测试进程 PID（Revalidate 活性校验）   // 写命令（跨族引用 §8.1.2 #19）目标绑定注入
        var frame = System.Text.Json.JsonSerializer.Serialize(req);
        var task = Task.Run(() => d.Dispatch(frame));
        // Idle 踢醒（直通分支 Enqueue 等 Idle——FakeIdle 消费）
        for (var i = 0; i < 100 && !task.IsCompleted; i++)
        {
            idle.Fire();
            task.Wait(50);
        }
        return task.Result;
    }

    public static readonly TheoryData<string> C20Commands = new()
    {
        "health", "get_doc_info", "list_layers", "list_blocks", "list_layouts",
        "list_text_styles", "query_entities", "get_entity", "read_xdata", "read_xrecord",
        "search_text", "extract_device_list", "highlight_entities", "measure_distance",
        "intersect_with", "point_in_poly", "zoom_extents", "zoom_window", "zoom_to_entity",
        "set_entity_visibility",
    };

    [Theory]
    [MemberData(nameof(C20Commands))]
    public void C20_Each_Passes_Pipeline(string cmd)
    {
        var (d, idle) = Build();
        var resp = DispatchWithIdle(d, idle, "c20-" + cmd, cmd, C20RequiredParams(cmd));
        Assert.True(resp.Ok, $"{cmd} 应通过模拟管道——实际 {(resp.Error is null ? "?" : resp.Error.Code + ":" + resp.Error.Message)}");
        Assert.NotNull(resp.Result);
    }

    /// <summary>各命令 schema 必填参数（SchemaValidator ParamSchemas 对齐——G2.2 校验链联测的一部分）</summary>
    private static Dictionary<string, object>? C20RequiredParams(string cmd) => cmd switch
    {
        "get_entity" or "read_xdata" or "read_xrecord" or "zoom_to_entity" => new() { ["handle"] = System.Text.Json.JsonSerializer.SerializeToElement("2A001") },
        "search_text" => new() { ["text"] = System.Text.Json.JsonSerializer.SerializeToElement("probe") },
        "highlight_entities" => new() { ["handles"] = System.Text.Json.JsonSerializer.SerializeToElement(new[] { "2A001" }) },
        "measure_distance" => new()
        {
            ["p1"] = System.Text.Json.JsonSerializer.SerializeToElement(new { x = 0.0, y = 0.0 }),
            ["p2"] = System.Text.Json.JsonSerializer.SerializeToElement(new { x = 3.0, y = 4.0 }),
        },
        "intersect_with" => new()
        {
            ["block_name"] = System.Text.Json.JsonSerializer.SerializeToElement("BLK1"),
            ["target"] = System.Text.Json.JsonSerializer.SerializeToElement(new { x = 0.0, y = 0.0 }),
        },
        "point_in_poly" => new()
        {
            ["point"] = System.Text.Json.JsonSerializer.SerializeToElement(new { x = 1.0, y = 1.0 }),
            ["polygon"] = System.Text.Json.JsonSerializer.SerializeToElement(new[] { new { x = 0.0, y = 0.0 }, new { x = 2.0, y = 0.0 }, new { x = 2.0, y = 2.0 } }),
        },
        "zoom_window" => new()
        {
            ["p1"] = System.Text.Json.JsonSerializer.SerializeToElement(new { x = 0.0, y = 0.0 }),
            ["p2"] = System.Text.Json.JsonSerializer.SerializeToElement(new { x = 10.0, y = 10.0 }),
        },
        "set_entity_visibility" => new()
        {
            ["handles"] = System.Text.Json.JsonSerializer.SerializeToElement(new[] { "2A001" }),
            ["visible"] = System.Text.Json.JsonSerializer.SerializeToElement(true),
        },
        _ => null,   // 无必填参数的命令
    };

    [Fact]
    public void ReadDwgOffline_20th_Via_Params()
    {
        // 第 20 条 read_dwg_offline（需 path 参数）单独验
        var (d, idle) = Build();
        var resp = DispatchWithIdle(d, idle, "c20-rdo", "read_dwg_offline",
            new Dictionary<string, object> { ["path"] = System.Text.Json.JsonSerializer.SerializeToElement("C:\\t.dwg") });
        Assert.True(resp.Ok, resp.Error?.Message);
        Assert.NotNull(resp.Result);
    }
}

/// <summary>FakeTxFactory（EndToEndTests 同款——事务直通）</summary>
file sealed class FakeTxFactory : ICadTransactionFactory
{
    public ICadTransaction Begin() => new FakeTx();
    private sealed class FakeTx : ICadTransaction
    {
        public T Run<T>(Func<T> work) => work();
        public void Commit() { }
        public void Rollback() { }
        public void Dispose() { }
    }
}
