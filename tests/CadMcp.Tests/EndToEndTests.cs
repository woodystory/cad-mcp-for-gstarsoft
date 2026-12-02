using CadMcp.Bridge.Commands;
using CadMcp.Bridge.Dispatch;
using CadMcp.Bridge.Execution;
using CadMcp.Shared.Envelope;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M1.5-3 create_line 端到端——SDP §7.1.5⑥ / M1.5 验收（帧→九步→Idle→锁→事务→画线→handle 回执）</summary>
public class EndToEndTests
{
    private sealed class FakeIdle : IIdleScheduler
    {
        public Action? Pending { get; private set; }
        public void OnIdle(Action work) => Pending = work;
        public void Reattach() { }
        public void Fire() => Pending?.Invoke();
    }

    /// <summary>Fake CAD：画线回调记录（真实 CAD 由 acad25 壳注入）</summary>
    private sealed class FakeCad
    {
        public List<(double x1, double y1, double x2, double y2)> Lines { get; } = new();
        public object DrawLine(string cmd, Dictionary<string, object> p)
        {
            var p1 = (System.Text.Json.JsonElement)p["p1"];
            var p2 = (System.Text.Json.JsonElement)p["p2"];
            var x1 = p1.GetProperty("x").GetDouble();
            var y1 = p1.GetProperty("y").GetDouble();
            var x2 = p2.GetProperty("x").GetDouble();
            var y2 = p2.GetProperty("y").GetDouble();
            Lines.Add((x1, y1, x2, y2));
            return new Dictionary<string, object> { ["handle"] = $"2A{Lines.Count:X3}", ["entity"] = "Line" };
        }
    }

    private (CommandDispatcher d, FakeIdle idle, FakeCad cad, FakeTxFactory f) Build()
    {
        var idle = new FakeIdle();
        var cad = new FakeCad();
        var table = typeof(IAcadCommand).Assembly
            .GetTypes().Where(t => typeof(IAcadCommand).IsAssignableFrom(t) && !t.IsInterface)
            .Select(t => (IAcadCommand)Activator.CreateInstance(t)!)
            .ToDictionary(c => c.Name, c => c);
        var executor = new MainThreadExecutor(idle);
        var factory = new FakeTxFactory();
        var invoker = new DocumentInvoker(() => true);
        var ctx = new CadOpContext { Executor = executor, Invoker = invoker, TxFactory = factory, CadOp = (cmd, p) => cad.DrawLine(cmd, p) };
        var d = new CommandDispatcher(table, "tok-correct", ctx);
        executor.Initialize();
        return (d, idle, cad, factory);
    }

    private sealed class FakeTxFactory : ICadTransactionFactory
    {
        public List<FakeTx> Created { get; } = new();
        public ICadTransaction Begin() { var tx = new FakeTx(); Created.Add(tx); return tx; }
    }

    private sealed class FakeTx : ICadTransaction
    {
        public bool Committed { get; private set; }
        public bool RolledBack { get; private set; }
        public T Run<T>(Func<T> work) { var r = work(); Committed = true; return r; }
        public void Commit() { }
        public void Rollback() => RolledBack = true;
        public void Dispose() { }
    }

    [Fact]
    public void CreateLine_Frame_To_Cad_Draw_To_Handle_Response()
    {
        var (d, idle, cad, _) = Build();
        // 注意：当前 Handler.Execute 仍是 NotImpl——端到端需 Handler 感知 ctx
        // M1.5-3 的最小端到端 = Dispatcher 层已就绪，create_line 真画线待 M2.3 Handler 实现
        // 此处验证：帧进→九步全过→（NotImpl 占位）——真实画线断言 M2.3 后补
        var frame = """{"id":"e2e-1","cmd":"create_line","auth_token":"tok-correct","params":{"p1":{"x":0,"y":0},"p2":{"x":100,"y":50}},"target":{"protocol":1,"pid":__PID__,"process_start_utc":"2026-01-01T00:00:00Z","document_id":"d"}}""";
        frame = frame.Replace("__PID__", Environment.ProcessId.ToString());
        // 直通分支走 ExecuteOnMainThread（Enqueue 等 Idle）——后台触发 Idle
        var fireTask = Task.Run(() => { Thread.Sleep(100); idle.Fire(); });
        var resp = d.Dispatch(frame);
        fireTask.Wait();
        Assert.NotNull(resp);
        // M1.7 CadOp 直通后：create_line 走 FakeCad 真画线 → ok:true
        Assert.True(resp.Ok, resp.Error?.Message ?? "");
        Assert.NotNull(resp.Result);
    }

    [Fact]
    public void ExecutionContext_Full_Chain_Executor_Lock_Tx_Cad()
    {
        // 不经 Handler 的直接执行链验证（ctx 三组件协作——M1.5 核心交付）
        var idle = new FakeIdle();
        var cad = new FakeCad();
        var executor = new MainThreadExecutor(idle);
        var factory = new FakeTxFactory();
        var invoker = new DocumentInvoker(() => true);
        executor.Initialize();

        var executed = false;
        executor.Enqueue(() =>
        {
            var result = invoker.Invoke<object>(tx => cad.DrawLine("create_line", new Dictionary<string, object>
            {
                ["p1"] = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>("{\"x\":0,\"y\":0}"),
                ["p2"] = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>("{\"x\":100,\"y\":50}"),
            }), factory);
            var dict = (Dictionary<string, object>)result;
            var handle = (string)dict["handle"];
            Assert.StartsWith("2A", handle);
            executed = true;
        });
        idle.Fire();

        Assert.True(executed);                                    // Idle 触发执行
        Assert.Single(cad.Lines);                                 // CAD 收到画线
        Assert.Equal((0, 0, 100, 50), cad.Lines[0]);              // 坐标正确
        Assert.True(factory.Created[0].Committed);                // 事务提交
        Assert.False(factory.Created[0].RolledBack);
    }

    [Fact]
    public void Failure_In_Work_Rolls_Back_And_Cad_Untouched_Semantics()
    {
        // 事务内失败→Rollback——FakeCad 记录已"画"但事务未提交=UNDO 零痕迹语义（真实 CAD 由 Abort 保证）
        var idle = new FakeIdle();
        var factory = new FakeTxFactory();
        var executor = new MainThreadExecutor(idle);
        var invoker = new DocumentInvoker(() => true);
        executor.Initialize();
        executor.Enqueue(() =>
        {
            Assert.Throws<InvalidOperationException>(() =>
                invoker.Invoke<string>(tx => throw new InvalidOperationException("第 N 项失败"), factory));
        });
        idle.Fire();
        Assert.True(factory.Created[0].RolledBack);               // 回滚触发
        Assert.False(factory.Created[0].Committed);               // 未提交
    }
}
