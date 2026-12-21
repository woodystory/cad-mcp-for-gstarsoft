using CadMcp.Bridge.Commands;
using CadMcp.Bridge.Dispatch;
using CadMcp.Shared.Envelope;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M1.4 编排域行为测试——SDP §7.3.1 薄桥⑥⑦⑧⑨⑩验收（token/四闸逐个/九步/双校验/隐私占位）</summary>
public class CommandDispatcherTests
{
    private static Dictionary<string, IAcadCommand> BuildTable()
        => typeof(IAcadCommand).Assembly
            .GetTypes().Where(t => typeof(IAcadCommand).IsAssignableFrom(t) && !t.IsInterface)
            .Select(t => (IAcadCommand)Activator.CreateInstance(t)!)
            .ToDictionary(c => c.Name, c => c);

    private static CommandDispatcher NewDispatcher()
        => new(BuildTable(), "tok-correct");

    private static string Frame(string id, string cmd, string? auth = "tok-correct", object? target = null)
    {
        var obj = new Dictionary<string, object> { ["id"] = id, ["cmd"] = cmd, ["auth_token"] = auth! };
        if (target is not null) obj["target"] = target;
        return System.Text.Json.JsonSerializer.Serialize(obj);
    }

    // ── ⑥ token 比对 ──
    [Fact]
    public void CheckToken_Wrong_Token_Fails_Fast()
    {
        var d = NewDispatcher();
        Assert.False(d.CheckToken("wrong", "tok-correct"));
        Assert.True(d.CheckToken("tok-correct", "tok-correct"));
    }

    [Fact]
    public void Dispatch_Wrong_Token_Returns_unauthorized_Before_Gates()
    {
        var d = NewDispatcher();
        // 坏 token + 未注册命令——应返回 unauthorized（⑥ 先于 ⑦ 四闸，快速失败）
        var resp = d.Dispatch(Frame("r1", "not_a_command", auth: "bad-token"));
        Assert.False(resp.Ok);
        Assert.Equal("unauthorized", resp.Error!.Code);
    }

    // ── ⑦ 四闸逐个 ──
    [Fact]
    public void Gate1_RunLisp_Hard_Denied()
    {
        var d = NewDispatcher();
        var resp = d.Dispatch(Frame("r2", "run_lisp"));
        Assert.Equal("POLICY_LISP_DENIED", resp.Error!.Code);
    }

    [Fact]
    public void Gate2_SendCode_Disabled()
    {
        var d = NewDispatcher();
        var resp = d.Dispatch(Frame("r3", "send_code"));
        Assert.Equal("POLICY_SENDCODE_DISABLED", resp.Error!.Code);
    }

    [Fact]
    public void Gate3_Unregistered_Command_Rejected()
    {
        var d = NewDispatcher();
        var resp = d.Dispatch(Frame("r4", "not_a_command"));
        Assert.Equal("UNKNOWN_COMMAND", resp.Error!.Code);
    }

    [Fact]
    public void Gate4_Schema_Violation_Returns_INVALID_PARAMS()
    {
        var d = NewDispatcher();
        // create_line 缺 p2（schema 必填）——INVALID_PARAMS + 原因含 p2
        var frame = """{"id":"r5","cmd":"create_line","auth_token":"tok-correct","params":{"p1":{"x":0,"y":0}}}""";
        frame = frame.Replace("__PID__", Environment.ProcessId.ToString());
        var resp = d.Dispatch(frame);
        Assert.Equal("INVALID_PARAMS", resp.Error!.Code);
        Assert.Contains("p2", resp.Error.Message);
    }

    [Fact]
    public void Gate4_Valid_Params_Pass_Gates()
    {
        var d = NewDispatcher();
        var frame = """{"id":"r6","cmd":"create_line","auth_token":"tok-correct","params":{"p1":{"x":0,"y":0},"p2":{"x":1,"y":1}},"target":{"protocol":1,"pid":__PID__,"process_start_utc":"2026-01-01T00:00:00Z","document_id":"d"}}""";
        frame = frame.Replace("__PID__", Environment.ProcessId.ToString());
        var resp = d.Dispatch(frame);
        // 四闸全过 → 分流到 Handler（NotImpl 占位错误——证明路由到了 Handler）
        Assert.Contains("未实现", resp.Error?.Message ?? "");
    }

    // ── ⑧ 九步：解析失败 ──
    [Fact]
    public void Dispatch_Bad_Json_Returns_INVALID_PARAMS()
    {
        var d = NewDispatcher();
        var resp = d.Dispatch("not-json-at-all");
        Assert.Equal("INVALID_PARAMS", resp.Error!.Code);
    }

    // ── ⑨ 双重校验（锁外 preflight：写命令必须带 target）──
    [Fact]
    public void Write_Command_Without_Target_Rejected()
    {
        var d = NewDispatcher();
        // create_line 四闸过但无 target → TARGET_UNCONFIRMED（锁外 preflight 拒）
        var frame = """{"id":"r7","cmd":"create_line","auth_token":"tok-correct","params":{"p1":{"x":0,"y":0},"p2":{"x":1,"y":1}}}""";
        frame = frame.Replace("__PID__", Environment.ProcessId.ToString());
        var resp = d.Dispatch(frame);
        Assert.Equal("TARGET_UNCONFIRMED", resp.Error!.Code);
    }

    [Fact]
    public void Read_Command_Without_Target_Passes_Preflight()
    {
        var d = NewDispatcher();
        // 读命令（health）不带 target 合法
        var frame = """{"id":"r8","cmd":"health","auth_token":"tok-correct"}""";
        frame = frame.Replace("__PID__", Environment.ProcessId.ToString());
        var resp = d.Dispatch(frame);
        // 进 Handler → NotImpl 占位（证明 preflight 未拦读命令）
        Assert.Contains("未实现", resp.Error?.Message ?? "");
    }

    // ── U2（v1.1 Track1.2 L2 补测）：写门禁 preflight 回归锁——delete_block_definition 无 target 必拒 ──
    // 价值：Revalidate 是本轮 C3 新接的线，无此锁则重构碰掉时 380 照绿、门禁静默失效（D1 的单测镜像）
    [Fact]
    public void U2_DeleteBlockDefinition_Without_Target_Rejected()
    {
        var d = NewDispatcher();
        var frame = """{"id":"r10","cmd":"delete_block_definition","auth_token":"tok-correct","params":{"block_name":"junk_block"}}""";
        var resp = d.Dispatch(frame);
        Assert.Equal("TARGET_UNCONFIRMED", resp.Error!.Code);
    }

    [Fact]
    public void U2_DeleteBlockDefinition_With_Target_Passes_Preflight()
    {
        var d = NewDispatcher();
        // 带 target（pid=当前测试进程——活性校验可过）→ preflight 放行，进 Handler NotImpl 占位
        var frame = """{"id":"r11","cmd":"delete_block_definition","auth_token":"tok-correct","params":{"block_name":"junk_block"},"target":{"protocol":1,"pid":__PID__,"process_start_utc":"2026-01-01T00:00:00Z","document_id":"d"}}""";
        frame = frame.Replace("__PID__", Environment.ProcessId.ToString());
        var resp = d.Dispatch(frame);
        Assert.Contains("未实现", resp.Error?.Message ?? "");
    }

    // ── U2 扩（v1.1 走查收口 2026-12-19）：erase_entity/delete_layer 纳入写门禁——无 target 必拒回归锁 ──
    [Fact]
    public void U2_EraseEntity_Without_Target_Rejected()
    {
        var d = NewDispatcher();
        var frame = """{"id":"r12","cmd":"erase_entity","auth_token":"tok-correct","params":{"handle":"junk_handle"}}""";
        var resp = d.Dispatch(frame);
        Assert.Equal("TARGET_UNCONFIRMED", resp.Error!.Code);
    }

    [Fact]
    public void U2_DeleteLayer_Without_Target_Rejected()
    {
        var d = NewDispatcher();
        var frame = """{"id":"r13","cmd":"delete_layer","auth_token":"tok-correct","params":{"name":"junk_layer"}}""";
        var resp = d.Dispatch(frame);
        Assert.Equal("TARGET_UNCONFIRMED", resp.Error!.Code);
    }

    // ── U2 扩（v1.1 Track1.3 2026-12-21）：purge_drawing 纳入写门禁——无 target 必拒回归锁 ──
    // dry_run=true 快照也是写面操作（门禁同构）——不因"看起来只读"而豁免
    [Fact]
    public void U2_PurgeDrawing_Without_Target_Rejected()
    {
        var d = NewDispatcher();
        var frame = """{"id":"r14","cmd":"purge_drawing","auth_token":"tok-correct","params":{"dry_run":true}}""";
        var resp = d.Dispatch(frame);
        Assert.Equal("TARGET_UNCONFIRMED", resp.Error!.Code);
    }

    [Fact]
    public void U2_PurgeDrawing_With_Target_Passes_Preflight()
    {
        var d = NewDispatcher();
        // 带 target（pid=当前测试进程——活性校验可过）→ preflight 放行，进直通分支分发
        var frame = """{"id":"r15","cmd":"purge_drawing","auth_token":"tok-correct","params":{"dry_run":true},"target":{"protocol":1,"pid":__PID__,"process_start_utc":"2026-01-01T00:00:00Z","document_id":"d"}}""";
        frame = frame.Replace("__PID__", Environment.ProcessId.ToString());
        var resp = d.Dispatch(frame);
        // 测试环境无 CAD ctx → NotImplementedException 占位错误（证明 preflight 未拦）
        Assert.Contains("未实现", resp.Error?.Message ?? "");
    }

    // ── ⑩ 隐私过滤占位（Sanitize 直通——M2.3 补完整规则）──
    [Fact]
    public void Sanitize_Passes_Through_In_M14()
    {
        var d = NewDispatcher();
        var resp = d.Dispatch(Frame("r9", "run_lisp"));   // 错误路径也经 Sanitize
        Assert.NotNull(resp.Error);                        // Sanitize 未破坏错误结构
    }
}
