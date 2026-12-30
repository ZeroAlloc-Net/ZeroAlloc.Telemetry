namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>
/// Serialises the tests that use the <see cref="ISampledOutService"/> source: a listener attached
/// by one of them would break the no-listener gates of the others.
/// </summary>
[CollectionDefinition(Name)]
public sealed class SampledOutCollection
{
    public const string Name = "Sampled-out service";
}
