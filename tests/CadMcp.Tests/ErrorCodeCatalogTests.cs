using CadMcp.Shared.Errors;
using Xunit;

namespace CadMcp.Tests;

/// <summary>T2 枚举↔ErrorCatalog↔error-codes.md 三方对账——SDP §7.3.1 契约③验收（M1.1-3）</summary>
public class ErrorCodeCatalogTests
{
    [Fact]
    public void Enum_Has_20_Entries()
    {
        Assert.Equal(20, Enum.GetNames<ErrorCode>().Length);
    }

    [Fact]
    public void Catalog_Covers_All_Enum_Entries()
    {
        foreach (var code in Enum.GetValues<ErrorCode>())
            Assert.True(ErrorCatalog.Catalog.ContainsKey(code), $"ErrorCatalog 缺 {code}");
        Assert.Equal(Enum.GetValues<ErrorCode>().Length, ErrorCatalog.Catalog.Count);
    }

    [Fact]
    public void Catalog_Entries_Have_NonEmpty_Message_And_Recovery()
    {
        foreach (var (code, entry) in ErrorCatalog.Catalog)
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Message), $"{code}.Message 空");
            Assert.False(string.IsNullOrWhiteSpace(entry.Recovery), $"{code}.Recovery 空");
        }
    }

    [Fact]
    public void ErrorCodes_Md_File_Covers_All_Enum_Entries()
    {
        // 一致性测试④：error-codes.md ↔ ErrorCode 枚举逐一对账（CI 守门——契约变更双侧同改同测）
        var md = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "contract", "error-codes.md"));
        foreach (var code in Enum.GetValues<ErrorCode>())
        {
            var wire = ErrorCatalog.WireCode(code);
            Assert.Contains(wire, md);
        }
    }

    [Fact]
    public void WireCode_Unauthorized_Keeps_V3_Lowercase()
    {
        Assert.Equal("unauthorized", ErrorCatalog.WireCode(ErrorCode.Unauthorized));
        Assert.Equal("SERVER_BUSY", ErrorCatalog.WireCode(ErrorCode.ServerBusy));
    }
}
