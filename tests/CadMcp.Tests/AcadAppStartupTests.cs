using CadMcp.Bridge.Lifecycle;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M1.3-1 六步启动序断言——SDP §7.3.1 薄桥①验收（每步可达）</summary>
public class AcadAppStartupTests
{
    [Fact]
    public void Initialize_Runs_All_Six_Steps_In_Order()
    {
        var app = new AcadApp();
        app.Initialize("tok-startup-test");
        Assert.Equal(6, app.Steps.Count);
        Assert.StartsWith("step1", app.Steps[0]);
        Assert.StartsWith("step2", app.Steps[1]);
        Assert.StartsWith("step3", app.Steps[2]);
        Assert.StartsWith("step4-commands:59", app.Steps[3]);   // 52 命令反射+batch_execute 编排
        Assert.StartsWith("step5", app.Steps[4]);
        Assert.StartsWith("step6", app.Steps[5]);
    }

    [Fact]
    public void BuildCommandTable_Finds_59_Commands()
    {
        // 52 命令池 + batch_execute 编排占位（M3.1-D1——薄桥校验/分流用）——M5-#33 十条新增
        // v1.1 Track1.2：+get_block_usage_stats +delete_block_definition（BlockUsageCommands 反射池）
        // v1.1 Track1.3：+purge_drawing（同文件反射池）
        var app = new AcadApp();
        Assert.Equal(59, app.BuildCommandTable());
    }
}
