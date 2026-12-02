using CadMcp.Server.Client;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M2.2-D3 失败处置矩阵（V9）——§4.5-D.1 全表逐行+未知回退</summary>
public class FailureMatrixTests
{
    [Theory]
    [InlineData("UNKNOWN_COMMAND", "自改参数")]
    [InlineData("INVALID_PARAMS", "修正后重试")]
    [InlineData("TARGET_LOST", "acad_health")]
    [InlineData("TARGET_CHANGED", "重绑后重试")]
    [InlineData("CONNECT_TIMEOUT", "安全重试")]
    [InlineData("READ_TIMEOUT", "queued")]
    [InlineData("WRITE_TIMEOUT", "先 acad_health")]
    [InlineData("TARGET_UNCONFIRMED", "先验证")]
    [InlineData("DOCUMENT_UNCONFIRMED", "acad_get_doc_info")]
    [InlineData("DOCUMENT_CHANGED", "重绑后重试")]
    [InlineData("AMBIGUOUS_TARGET", "pid:")]
    [InlineData("TARGET_NOT_FOUND", "请重启 AutoCAD 初始化建立连接")]
    [InlineData("SERVER_BUSY", "稍后重试安全")]
    [InlineData("EXECUTION_ERROR", "UNDO 零痕迹")]
    public void Matrix_Row_Recovery_Semantics(string code, string expectedKeyword)
    {
        Assert.Contains(expectedKeyword, FailureMatrix.Recovery(code));
    }

    [Fact]
    public void Unknown_Code_Falls_Back()
    {
        Assert.Contains("acad_health", FailureMatrix.Recovery("SOMETHING_NEW"));
    }

    /// <summary>全仓已知错误码清单（17 条——2026-11-20 全仓 grep 盘点：Dispatch/Gate/Resolver/Binding/Matrix 产生点）</summary>
    private static readonly string[] KnownErrorCodes =
    [
        // Dispatcher 直构
        "UNKNOWN_COMMAND", "INVALID_PARAMS", "EXECUTION_ERROR",
        // 薄桥四闸+token（M1.4/M1.5 产物——M2.2 自查 #2 补入）
        "POLICY_LISP_DENIED", "POLICY_SENDCODE_DISABLED", "unauthorized",
        // CallGates（M2.0-D5）
        "POLICY_READONLY",
        // Resolver/Binding（M2.1-D1/D2）
        "TARGET_NOT_FOUND", "AMBIGUOUS_TARGET", "TARGET_CHANGED", "TARGET_LOST",
        "TARGET_UNCONFIRMED", "DOCUMENT_UNCONFIRMED", "DOCUMENT_CHANGED",
        // PluginClient（M2.2-D2）
        "SERVER_BUSY",
        // 超时（M2.2-D1/D3）
        "READ_TIMEOUT", "WRITE_TIMEOUT",
        // CONNECT_TIMEOUT：矩阵行先于代码实现（D4 真机联调时 PluginClient catch TimeoutException 组码）——防呆先行
        "CONNECT_TIMEOUT",
    ];

    [Fact]
    public void Matrix_Covers_All_Known_Error_Codes()
    {
        // 闭环守门（17 条全量——自查 #3 修正：清单来源=全仓盘点非人脑记忆）
        var missing = KnownErrorCodes.Where(code => !FailureMatrix.All.ContainsKey(code)).ToList();
        Assert.True(missing.Count == 0, $"已知错误码缺矩阵行: {string.Join(",", missing)}");
    }

    [Fact]
    public void Matrix_Has_No_Zombie_Codes()
    {
        // 反向断言：矩阵行必须 ⊆ 已知清单（矩阵写死码但代码早改名=僵尸行检测）
        var known = KnownErrorCodes.ToHashSet();
        var zombies = FailureMatrix.All.Keys.Where(k => !known.Contains(k)).ToList();
        Assert.True(zombies.Count == 0, $"矩阵僵尸行（代码中已无此错误码）: {string.Join(",", zombies)}");
    }
}
