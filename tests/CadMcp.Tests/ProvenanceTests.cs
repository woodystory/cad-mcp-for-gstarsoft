using CadMcp.Shared;

namespace CadMcp.Tests;

public class ProvenanceTests
{
    [Fact]
    public void BuildTag_与算法重算一致()
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        var bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(
            "cad-mcp-for-gstarsoft|woodystory|https://github.com/woodystory/cad-mcp-for-gstarsoft"));
        Assert.Equal(Convert.ToHexString(bytes)[..8].ToLowerInvariant(), Provenance.BuildTag);
    }

    [Fact]
    public void MintId_格式与前缀()
        => Assert.Matches(@"^s-b8495501-[0-9a-f]{6}$", Provenance.MintId("s"));

    [Fact]
    public void MintId_并发唯一性()
    {
        var ids = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.For(0, 1000, _ => ids.Add(Provenance.MintId("p")));
        Assert.Equal(1000, ids.Distinct().Count());
    }
}
