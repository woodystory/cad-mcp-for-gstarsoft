using CadMcp.Server.Config;
using Xunit;

namespace CadMcp.Tests;

/// <summary>M2.0-D1 运行配置三层装载（V7）——CLI>env>文件 + 预算校验</summary>
public class DwgMcpConfigTests : IDisposable
{
    private readonly List<string> _envCleanup = new();

    private void SetEnv(string k, string v)
    {
        Environment.SetEnvironmentVariable(k, v);
        _envCleanup.Add(k);
    }

    public void Dispose()
    {
        foreach (var k in _envCleanup) Environment.SetEnvironmentVariable(k, null);
    }

    [Fact]
    public void File_Only_Loads()
    {
        var tmp = Path.GetTempFileName();
        File.WriteAllText(tmp, """{"transport":"http","httpPort":9999}""");
        var cfg = DwgMcpConfig.Load([], tmp);
        Assert.Equal("http", cfg.Transport);
        Assert.Equal(9999, cfg.HttpPort);
        File.Delete(tmp);
    }

    [Fact]
    public void Env_Overrides_File()
    {
        var tmp = Path.GetTempFileName();
        File.WriteAllText(tmp, """{"transport":"http"}""");
        SetEnv("DWGMCP_TRANSPORT", "stdio");
        var cfg = DwgMcpConfig.Load([], tmp);
        Assert.Equal("stdio", cfg.Transport);            // env > 文件
        File.Delete(tmp);
    }

    [Fact]
    public void Cli_Overrides_Env()
    {
        var tmp = Path.GetTempFileName();
        File.WriteAllText(tmp, """{"transport":"http"}""");
        SetEnv("DWGMCP_TRANSPORT", "stdio");
        var cfg = DwgMcpConfig.Load(["--transport", "http"], tmp);
        Assert.Equal("http", cfg.Transport);             // CLI > env > 文件
        File.Delete(tmp);
    }

    [Fact]
    public void Budget_OutOfRange_Throws()
    {
        var cfg = new DwgMcpConfig { ResponseBudgetBytes = 20_000_000 };
        Assert.Throws<InvalidOperationException>(() => cfg.ValidateResponseBudget());
        var ok = new DwgMcpConfig { ResponseBudgetBytes = 1_500_000 };
        ok.ValidateResponseBudget();                     // 合法值不抛
    }


    [Fact]
    public void Cli_Port_Overrides_Env_And_File()
    {
        var tmp = Path.GetTempFileName();
        File.WriteAllText(tmp, """{"httpPort":1111}""");
        SetEnv("DWGMCP_HTTP_PORT", "2222");
        var cfg = DwgMcpConfig.Load(["--port", "3333"], tmp);
        Assert.Equal(3333, cfg.HttpPort);                // CLI > env(2222) > 文件(1111)
        File.Delete(tmp);
    }

    [Fact]
    public void Cli_Budget_Overrides_Env()
    {
        SetEnv("DWGMCP_BUDGET", "500000");
        var cfg = DwgMcpConfig.Load(["--budget", "2000000"], null);
        Assert.Equal(2000000, cfg.ResponseBudgetBytes);  // CLI > env
    }

    [Fact]
    public void Env_Port_Overrides_File()
    {
        var tmp = Path.GetTempFileName();
        File.WriteAllText(tmp, """{"httpPort":1111}""");
        SetEnv("DWGMCP_HTTP_PORT", "2222");
        var cfg = DwgMcpConfig.Load([], tmp);
        Assert.Equal(2222, cfg.HttpPort);                // env > 文件
        File.Delete(tmp);
    }

    [Fact]
    public void Invalid_Env_Number_Falls_Back_To_File()
    {
        var tmp = Path.GetTempFileName();
        File.WriteAllText(tmp, """{"httpPort":1111}""");
        SetEnv("DWGMCP_HTTP_PORT", "not_a_number");
        var cfg = DwgMcpConfig.Load([], tmp);
        Assert.Equal(1111, cfg.HttpPort);                // 非法 env 静默回退文件值
        File.Delete(tmp);
    }

    [Fact]
    public void Defaults_ReadOnly_True_SendCode_False()
    {
        var cfg = DwgMcpConfig.Load([], null);
        Assert.False(cfg.ReadOnlyPolicy);                // 发布语义默认可写（P-06 实测改——2026-12-03；DWGMCP_READONLY 可收紧）
        Assert.False(cfg.SendCodeEnabled);               // send_code 恒关
        Assert.Equal(["2023", "2024", "2025", "2026"], cfg.SupportedVersions);   // 序 6：浩辰四版本批（acad 原 [2025,2026,2027]）
    }

    [Fact]
    public void FindConfigFileIn_Hits_ExeDir_When_Cwd_Misses()
    {
        // E-05 排障产物：宿主 spawn 的 CWD 不可控——exe 同目录兜底必须生效
        var cwd = Directory.CreateTempSubdirectory();
        var exeDir = Directory.CreateTempSubdirectory();
        File.WriteAllText(Path.Combine(exeDir.FullName, "dwgmcp.server.json"), """{"readOnlyPolicy":true}""");
        try
        {
            var hit = DwgMcpConfig.FindConfigFileIn([cwd.FullName, exeDir.FullName]);
            Assert.NotNull(hit);
            Assert.True(hit.StartsWith(exeDir.FullName));  // 命中 exe 目录候选
            var cfg = DwgMcpConfig.Load([], hit);
            Assert.True(cfg.ReadOnlyPolicy);               // 文件层配置生效
        }
        finally
        {
            Directory.Delete(cwd.FullName, true);
            Directory.Delete(exeDir.FullName, true);
        }
    }

    [Fact]
    public void FindConfigFileIn_DirOrder_FirstWins()
    {
        // 候选序优先级：目录序首个命中胜出（CWD 优先于 exe 目录——向后兼容）
        var d1 = Directory.CreateTempSubdirectory();
        var d2 = Directory.CreateTempSubdirectory();
        File.WriteAllText(Path.Combine(d1.FullName, "dwgmcp.server.json"), """{"readOnlyPolicy":true}""");
        File.WriteAllText(Path.Combine(d2.FullName, "dwgmcp.server.json"), """{"readOnlyPolicy":false}""");
        try
        {
            var hit = DwgMcpConfig.FindConfigFileIn([d1.FullName, d2.FullName]);
            Assert.NotNull(hit);
            Assert.True(hit.StartsWith(d1.FullName));
            var cfg = DwgMcpConfig.Load([], hit);
            Assert.True(cfg.ReadOnlyPolicy);               // d1（序首）true 胜出
        }
        finally
        {
            Directory.Delete(d1.FullName, true);
            Directory.Delete(d2.FullName, true);
        }
    }
}
