using CadMcp.Bridge.Commands;
using CadMcp.Bridge.Dispatch;
using CadMcp.Shared.Envelope;
using Xunit;

namespace CadMcp.Tests;

/// <summary>⑬ NsMapper 适配层验收（§7.1.4⑬）：别名表/替代写法登记自证 + diag 字段回执样例。
/// diag 样例构造 = 人为注入非法参数触发错误路径——回执 diag 带原始值+类型（§7.1.4⑬ 验收原文）。</summary>
public class NsMapperTests
{
    [Fact]
    public void AliasTable_SelfDocumenting()
    {
        // 别名表自证：4 命名空间级 + 2 程序集级条目
        Assert.True(NsMapper.AliasTable.ContainsKey("DatabaseServices"));
        Assert.True(NsMapper.AliasTable.ContainsKey("Geometry"));
        Assert.Contains("GrxCAD", NsMapper.AliasTable["ApplicationServices"]);
        Assert.Contains("Gssoft.Gscad", NsMapper.AliasTable["ApplicationServices"]);
        Assert.Contains("gmdb", NsMapper.AliasTable["asm-2023"]);
        Assert.Contains("GcDbMgd", NsMapper.AliasTable["asm-2024+"]);
    }

    [Fact]
    public void FallbackRegistry_Known_Missing_Api()
    {
        // 选型调研已知缺失：Utils.EntLast 有替代写法；未登记 API 返回 null
        Assert.NotNull(NsMapper.TryGetFallback("Utils.EntLast"));
        Assert.Null(NsMapper.TryGetFallback("NonExistent.Api"));
    }

    [Fact]
    public void Diag_Sample_Invalid_Handle_Carries_Raw_Value_And_Type()
    {
        // §7.1.4⑬ 验收原文样例：get_entity 传不存在 handle → diag 带原始值+类型
        // 构造：未注册命令表 + 直通异常路径——用_fake CadOp 抛"句柄 XYZ 未找到"
        var handler = new ThrowingHandler("句柄 1F2A 未找到");
        var d = new CommandDispatcher(
            new Dictionary<string, IAcadCommand> { ["get_entity"] = handler }, "tok");

        var frame = System.Text.Json.JsonSerializer.Serialize(new McpRequest
        {
            Id = "diag-sample",
            Cmd = "get_entity",
            Params = new Dictionary<string, object>
            {
                ["handle"] = System.Text.Json.JsonSerializer.SerializeToElement("1F2A"),
            },
            AuthToken = "tok",
        });
        var resp = d.Dispatch(frame);

        Assert.False(resp.Ok);
        Assert.NotNull(resp.Error);
        Assert.NotNull(resp.Error!.Diag);
        Assert.True(resp.Error.Diag!.ContainsKey("handle"), "diag 应含 handle 原始值");
        Assert.Equal("1F2A", resp.Error.Diag!["handle"].ToString());
        Assert.Contains("JsonElement", resp.Error.Diag["handle_type"].ToString()!);
    }

    /// <summary>抛错 Handler（diag 路径触发器——模拟浩辰壳 CadOps 找不到 handle 的异常）</summary>
    private sealed class ThrowingHandler : IAcadCommand
    {
        private readonly string _message;
        public ThrowingHandler(string message) { _message = message; }
        public string Name => "get_entity";
        public McpResponse Execute(McpRequest req) => throw new InvalidOperationException(_message);
    }
}
