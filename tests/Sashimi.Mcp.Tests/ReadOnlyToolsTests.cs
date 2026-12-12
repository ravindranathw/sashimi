using System.Reflection;
using ModelContextProtocol.Server;
using Sashimi.Core.Composition;
using Sashimi.Mcp.Tools;

namespace Sashimi.Mcp.Tests;

public class ReadOnlyToolsTests
{
    [Fact]
    public void Every_read_only_name_is_a_real_tool()
    {
        var tools = typeof(LifecycleTools).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Select(m => m.GetCustomAttribute<McpServerToolAttribute>()?.Name)
            .OfType<string>()
            .ToHashSet();

        Assert.All(ReadOnlyTools.Names, name => Assert.Contains(name, tools));
    }
}
