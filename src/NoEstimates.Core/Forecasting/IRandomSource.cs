namespace NoEstimates.Core.Forecasting;

/// <summary>Abstracts randomness so Monte Carlo forecasts are deterministic (seedable) in tests.</summary>
public interface IRandomSource
{
    /// <summary>Returns a non-negative random integer less than <paramref name="maxExclusive"/>.</summary>
    int Next(int maxExclusive);
}

/// <summary>Default <see cref="IRandomSource"/> over <see cref="Random"/>; pass a seed for repeatability.</summary>
public sealed class SystemRandomSource : IRandomSource
{
    private readonly Random _random;

    public SystemRandomSource(int? seed = null) => _random = seed is { } s ? new Random(s) : new Random();

    public int Next(int maxExclusive) => _random.Next(maxExclusive);
}
