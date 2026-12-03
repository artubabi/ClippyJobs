using ClippyJobs.McpServer.Domain.Tools;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

namespace ClippyJobs.McpServer.Infrastructure.Tools.Fluent;

/// <summary>
/// Describes one read-only tool in a fluent way: <c>ToolBuilder.Named(...).Describes(...).Takes(...).Calls&lt;TService&gt;(...)</c>.
/// Every tool of this server is read-only (arc42 5.7), so the annotations are fixed.
/// </summary>
public sealed class ToolBuilder
{
    private readonly string _name;
    private string _description = string.Empty;
    private IReadOnlyList<ToolArgument> _arguments = [];

    private ToolBuilder(string name) => _name = name;

    public static ToolBuilder Named(string name) => new(name);

    public ToolBuilder Describes(string description)
    {
        _description = description;
        return this;
    }

    public ToolBuilder Takes(IReadOnlyList<ToolArgument> arguments)
    {
        _arguments = arguments;
        return this;
    }

    public McpServerTool Calls<TService>(Func<TService, ToolArguments, CancellationToken, Task<ToolOutput>> handler)
        where TService : notnull =>
        new FluentTool(_name, _description, _arguments, (services, arguments, cancellationToken) => handler(services.GetRequiredService<TService>(), arguments, cancellationToken));

    public McpServerTool Calls<TService>(Func<TService, ToolArguments, ToolOutput> handler)
        where TService : notnull =>
        Calls<TService>((service, arguments, _) => Task.FromResult(handler(service, arguments)));
}
