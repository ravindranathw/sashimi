using Microsoft.Extensions.DependencyInjection;
using Sashimi.Core.Composition;
using Sashimi.Core.Refinement;

namespace Sashimi.Mcp.Tests;

/// <summary>Guards that the DI graph the server composes actually resolves the refinement surface.</summary>
public class CompositionTests
{
    [Fact]
    public async Task RefinementService_and_its_dependencies_resolve_from_the_container()
    {
        var options = ServerOptions.FromEnvironment() with
        {
            StateRoot = Path.Combine(Path.GetTempPath(), "sashimi-di", Guid.NewGuid().ToString("N")),
        };

        await using var provider = new ServiceCollection().AddSashimi(options).BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<RefinementService>());
        Assert.NotNull(provider.GetRequiredService<IRefinementStore>());
        Assert.NotNull(provider.GetRequiredService<IRefinementSuggester>());
        Assert.NotNull(provider.GetRequiredService<IDraftKeyAllocator>());
        Assert.NotNull(provider.GetRequiredService<IAuthoredBacklogWriter>());
    }
}
