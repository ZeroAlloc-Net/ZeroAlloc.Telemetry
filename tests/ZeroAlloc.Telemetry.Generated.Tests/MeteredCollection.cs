namespace ZeroAlloc.Telemetry.Generated.Tests;

/// <summary>
/// Serialises the tests that use the <see cref="IMeteredService"/> meter: a listener attached by one
/// of them enables its instruments for all of them.
/// </summary>
[CollectionDefinition(Name)]
public sealed class MeteredCollection
{
    public const string Name = "Metered service";
}
