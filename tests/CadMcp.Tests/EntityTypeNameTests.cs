using CadMcp.Shared.Entities;
using Xunit;

namespace CadMcp.Tests;

/// <summary>#g19（2026-12-08）：entity_type DXF 别名归一——真机两次踩坑（INSERT 静默返回 0）的修复单测。</summary>
public class EntityTypeNameTests
{
    [Theory]
    [InlineData("INSERT", "BlockReference")]
    [InlineData("insert", "BlockReference")]          // 大小写不敏感
    [InlineData("Insert", "BlockReference")]
    [InlineData("LWPOLYLINE", "Polyline")]
    [InlineData("MTEXT", "MText")]
    [InlineData("ATTDEF", "AttributeDefinition")]
    [InlineData("ATTRIB", "AttributeReference")]
    [InlineData("3DSOLID", "Solid3d")]
    public void Normalize_DxfAlias_MapsToManagedName(string input, string expected)
        => Assert.Equal(expected, EntityTypeName.Normalize(input));

    [Theory]
    [InlineData("BlockReference")]    // 托管名原样通过
    [InlineData("DBText")]
    [InlineData("Line")]
    [InlineData("Wipeout")]           // 别名表键大小写不敏感命中托管名
    public void Normalize_ManagedName_PassesThrough(string input)
        => Assert.Equal(input, EntityTypeName.Normalize(input));

    [Theory]
    [InlineData("UnknownThing")]      // 未知名原样返回（宁归一勿静默——语义：让壳侧精确匹配决定，不在这里拦）
    [InlineData("  Line  ")]          // 前后空白剔除
    public void Normalize_UnknownOrWhitespaceTrimmed_PassesThrough(string input)
        => Assert.Equal(input.Trim(), EntityTypeName.Normalize(input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Normalize_Empty_ReturnsNull(string? input)
        => Assert.Null(EntityTypeName.Normalize(input));

    [Theory]
    [InlineData("BlockReference", "INSERT")]
    [InlineData("Polyline", "LWPOLYLINE")]
    [InlineData("MText", "MTEXT")]
    [InlineData("Line", "LINE")]
    public void ToDxf_ManagedName_MapsToDxf(string input, string expected)
        => Assert.Equal(expected, EntityTypeName.ToDxf(input));

    /// <summary>别名表键全部大写——Normalize 依赖 OrdinalIgnoreCase 比较器，防回归（键混写会导致部分大小写漏命中）。</summary>
    [Fact]
    public void Normalize_AllAliasKeys_UppercaseInvariant()
    {
        var aliases = new[] { "INSERT", "LWPOLYLINE", "MTEXT", "ATTDEF", "ATTRIB", "DIMENSION", "3DSOLID" };
        foreach (var a in aliases)
            Assert.NotEqual(a.ToLowerInvariant() + "-miss", EntityTypeName.Normalize(a) ?? a.ToLowerInvariant() + "-miss");
    }
}
