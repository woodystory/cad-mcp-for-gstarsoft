using CadMcp.Shared.Envelope;

namespace CadMcp.Bridge.Commands;

/// <summary>M3.1-D1 编排命令占位——batch_execute 由 Dispatcher 直通分支分流到 BatchExecutor（此类仅为命令表注册占位）</summary>
public sealed class BatchExecuteCommand : IAcadCommand
{
    public string Name => "batch_execute";
    public McpResponse Execute(McpRequest req) => throw new NotImplementedException("编排命令——由直通分支 BatchExecutor 分流");
}
