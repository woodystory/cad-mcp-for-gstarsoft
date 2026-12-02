using CadMcp.Server.Client;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M2.1-D2 绑定组（V5）——四守卫/Validate 三查/Commit 对账/Recovery 文案</summary>
public class TargetBindingTests
{
    private TargetBinding Fresh() => new();

    // ===== ⑫ 四守卫 =====
    [Fact]
    public void Guard_Lost_Check()
    {
        var b = Fresh();
        b.Capture("111", "Drawing1");
        b.ValidateBeforeSend(processAlive: false, currentGeneration: 1);   // 触发 lost
        Assert.Equal(BindingVerdict.TargetLost, b.CheckGuards());          // 守卫② lost 检查
    }

    [Fact]
    public void Guard_Instance_Unconfirmed()
    {
        var b = Fresh();
        b.InstanceVerified = false;                                        // 未验证
        Assert.Equal(BindingVerdict.TargetUnconfirmed, b.CheckGuards());   // 守卫③
    }

    [Fact]
    public void Guard_Document_Unconfirmed()
    {
        var b = Fresh();
        b.InstanceVerified = true;
        b.DocumentVerified = false;
        Assert.Equal(BindingVerdict.DocumentUnconfirmed, b.CheckGuards()); // 守卫④
    }

    [Fact]
    public void Guards_Pass_When_All_Verified()
    {
        var b = Fresh();
        b.Capture("111", "Drawing1");
        Assert.Equal(BindingVerdict.Pass, b.CheckGuards());
    }

    // ===== ⑬ Validate 三查 =====
    [Fact]
    public void Validate_Process_Dead()
    {
        var b = Fresh();
        b.Capture("111", "D1");
        Assert.Equal(BindingVerdict.TargetLost, b.ValidateBeforeSend(processAlive: false, 1));
    }

    [Fact]
    public void Validate_Generation_Changed()
    {
        var b = Fresh();                                                   // Generation=1
        b.Capture("111", "D1");
        Assert.Equal(BindingVerdict.TargetChanged, b.ValidateBeforeSend(processAlive: true, 2));  // 变=2
    }

    [Fact]
    public void Validate_Pass_Same_Generation()
    {
        var b = Fresh();
        b.Capture("111", "D1");
        Assert.Equal(BindingVerdict.Pass, b.ValidateBeforeSend(processAlive: true, 1));
    }

    // ===== ⑭ Commit 对账 =====
    [Fact]
    public void Commit_Match_Advances_Generation()
    {
        var b = Fresh();                                                   // Gen=1
        b.Capture("111", "Drawing1");
        var r = b.Commit("Drawing1");
        Assert.True(r.Ok);
        Assert.Equal(2, b.Generation);                                     // 推进
    }

    [Fact]
    public void Commit_Mismatch_Parallel_Display()
    {
        var b = Fresh();
        b.Capture("111", "Drawing1");                                      // 预期
        var r = b.Commit("Drawing9");                                      // 观察
        Assert.False(r.Ok);
        Assert.Equal("DOCUMENT_CHANGED", r.ErrorCode);
        Assert.Equal("Drawing1", r.Expected);                              // 并列展示
        Assert.Equal("Drawing9", r.Observed);
        Assert.Contains("acad_get_doc_info", r.Recovery!);                       // 恢复命令串
    }

    // ===== ⑮ Recovery 文案 =====
    [Fact]
    public void Recovery_Text_Structured()
    {
        var b = Fresh();
        var text = b.RecoveryText();
        Assert.Contains("acad_health", text);
        Assert.Contains("acad_query_entities", text);                      // list→switch→verify 语义
        Assert.Contains("pid:", text);                                     // 多实例指引
    }
}
