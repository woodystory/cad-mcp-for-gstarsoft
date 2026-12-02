using Xunit;

namespace CadMcp.Tests;

/// <summary>M1.0 冒烟——CI 基线（骨架编译+工程引用链）</summary>
public class SmokeTests
{
    [Fact]
    public void Solution_Compiles_And_References_Are_Wired()
    {
        // Shared 信封往返将在 M1.1 填充；此处仅验证四工程引用链 + 枚举计数
        var count = System.Enum.GetNames(typeof(CadMcp.Shared.Errors.ErrorCode)).Length;
        Assert.Equal(20, count);  // §7.3.0 登记表权威值：错误码 20 项
    }
}
