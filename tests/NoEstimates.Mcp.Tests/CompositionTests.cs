using Microsoft.Extensions.DependencyInjection;
using NoEstimates.Core.Composition;
using NoEstimates.Core.Refinement;

namespace NoEstimates.Mcp.Tests;

/// <summary>Guards that the DI graph the server composes actually resolves the refinement surface.</summary>
public class CompositionTests
{
    [Fact]
    public async Task RefinementService_and_its_dependencies_resolve_from_the_container()
    {
        var options = ServerOptions.FromEnvironment() with
        {
            StateRoot = Path.Combine(Path.GetTempPath(), "noestimates-di", Guid.NewGuid().ToString("N")),
        };

        await using var provider = new ServiceCollection().AddNoEstimates(options).BuildServiceProvider();

        Assert.NotNull(provider.GetRequiredService<RefinementService>());
        Assert.NotNull(provider.GetRequiredService<IRefinementStore>());
        Assert.NotNull(provider.GetRequiredService<IRefinementSuggester>());
        Assert.NotNull(provider.GetRequiredService<IDraftKeyAllocator>());
        Assert.NotNull(provider.GetRequiredService<IAuthoredBacklogWriter>());
    }
}
