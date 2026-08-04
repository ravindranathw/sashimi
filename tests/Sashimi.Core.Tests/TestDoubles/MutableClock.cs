using Sashimi.Core.Workflow;

namespace Sashimi.Core.Tests.TestDoubles;

/// <summary>Deterministic <see cref="IClock"/> for tests; advance time explicitly.</summary>
public sealed class MutableClock : IClock
{
    public MutableClock(DateTimeOffset start) => UtcNow = start;

    public DateTimeOffset UtcNow { get; set; }

    public void Advance(TimeSpan by) => UtcNow += by;
}
