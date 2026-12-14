using System.IO.Pipes;
using System.Text;
using CadMcp.Server.Discovery;
using CadMcp.Shared.Envelope;
using CadMcp.Server.Orchestration;
using CadMcp.Shared.Discovery;

namespace CadMcp.Server.Client;

/// <summary>SDP §7.1.4⑯⑱ — PluginClient（M2.2-D2）：短连接 connect-per-request + 8 并发闸满即拒</summary>
public sealed class PluginClient : LoggedCall.ISendBoundAsync
{
    private readonly SemaphoreSlim _gate = new(8, 8);      // ⑱ 8 并发闸（满即拒）
    private readonly string _pipeName;
    private readonly string _token;                        // 收敛批项 2：token 来源=发现文件（非硬编码）

    public PluginClient(string pipeName, string token, LoggedCall.TargetBindingOwner? owner = null)
    {
        _pipeName = pipeName;
        _token = token;
        Owner = owner;
    }

    /// <summary>D4 联调：target 注入源（pid/document_id——薄桥锁内复验消费）</summary>
    public LoggedCall.TargetBindingOwner? Owner { get; set; }

    /// <summary>收敛批项 2：从 Resolver 匹配结果建 Client（pipeName+token 均来自发现文件）</summary>
    public static PluginClient FromDiscovery(DiscoveryInfo match, LoggedCall.TargetBindingOwner? owner = null)
        => new(match.Endpoint, match.Token, owner);

    /// <summary>⑯ 短连接派单（ISendBoundAsync 真实现——M2.1 替身退役）</summary>
    public object? Send(string bridgeCommand, Dictionary<string, object> payload)
    {
        // target 注入（D4 联调发现：薄桥九步锁内复验要求顶层 target——防写错图机制）
        Dictionary<string, object>? targetField = null;
        if (Owner is not null)
        {
            targetField = new Dictionary<string, object>
            {
                ["protocol"] = 1,
                ["pid"] = int.Parse(Owner.Pid!),
                ["process_start_utc"] = DateTime.UtcNow.ToString("o"),
                ["document_id"] = Owner.DocumentId!,
            };
        }
        // ⑱ 并发闸：满即拒（第 9 个不排队——即时 SERVER_BUSY）
        if (_gate.CurrentCount == 0)
            throw new InvalidOperationException("SERVER_BUSY: 8 并发已满——稍后重试安全（无排队无抢占）");

        var acquired = false;
        try
        {
            _gate.Wait();          // 拿闸（有位才往下）
            acquired = true;

            // ⑯ connect-per-request：新建→发→收→Dispose
            using var pipe = new NamedPipeClientStream(".", _pipeName,
                PipeDirection.InOut, PipeOptions.Asynchronous);
            try
            {
                pipe.Connect(5000);    // connect timeout（§矩阵：安全重试）
            }
            catch (TimeoutException)
            {
                throw new InvalidOperationException("CONNECT_TIMEOUT: 管道连接超时（5s）——安全重试（未投递，无副作用）");
            }
            var framing = new Framing();

            var frame = System.Text.Json.JsonSerializer.Serialize(new
            {
                id = CadMcp.Shared.Provenance.MintId("s"),
                cmd = bridgeCommand,
                auth_token = _token,                             // 收敛批项 2：来自发现文件
                @params = payload,
                target = targetField,                            // 顶层 target（薄桥 Revalidate/锁内复验消费）
            });
            framing.WriteLine(pipe, frame);
            var resp = framing.ReadLine(pipe);
            var result = new Dictionary<string, object> { ["raw"] = resp ?? "" };
            // 契约② Dispatcher 对账（M3.1 自查②修复）：回执 _target.document_id vs 发送预期 document_id——不一致附 _mismatch
            try
            {
                if (resp is not null && Owner?.DocumentId is not null)
                {
                    var doc = System.Text.Json.JsonDocument.Parse(resp);
                    if (doc.RootElement.TryGetProperty("result", out var resEl) && resEl.TryGetProperty("_target", out var tEl)
                        && tEl.TryGetProperty("document_id", out var didEl))
                    {
                        var actual = didEl.GetString() ?? "";
                        result["_target_actual"] = actual;
                        if (!actual.Contains(Owner.DocumentId) && actual != Owner.DocumentId)
                            result["_target_mismatch"] = $"预期 {Owner.DocumentId} 实际 {actual}——防写错图对账告警";
                    }
                }
            }
            catch { /* 回执非 JSON/_target 缺失——对账跳过（查询类无 _target 正常） */ }
            return result;
        }
        finally
        {
            if (acquired) _gate.Release();    // 闸释放（短连接已 Dispose）
        }
    }
}
