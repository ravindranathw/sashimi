using System.Reflection;
using ModelContextProtocol.Server;

namespace NoEstimates.Mcp.Tests;

/// <summary>
/// Guardrail: the whole MCP surface must never speak in hours. No tool parameter and no property of any
/// returned view may mention "hour". This enforces the core #NoEstimates contract at the boundary.
/// </summary>
public class NoHourFieldsTests
{
    private static Assembly McpAssembly => typeof(StateView).Assembly;

    [Fact]
    public void No_tool_parameter_mentions_hours()
    {
        var toolMethods = McpAssembly.GetTypes()
            .Where(t => t.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
            .Where(m => m.GetCustomAttribute<McpServerToolAttribute>() is not null)
            .ToList();

        Assert.NotEmpty(toolMethods);

        foreach (var method in toolMethods)
        {
            foreach (var parameter in method.GetParameters())
            {
                Assert.DoesNotContain("hour", parameter.Name ?? "", StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void No_view_property_mentions_hours()
    {
        var viewTypes = McpAssembly.GetTypes()
            .Where(t => t.IsPublic && t.Name.EndsWith("View", StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(viewTypes);

        foreach (var type in viewTypes)
        {
            foreach (var property in type.GetProperties())
            {
                Assert.DoesNotContain("hour", property.Name, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
