namespace OpenKoqis.Shared.Infrastructure.IntegrationTests.Fixtures;

/// <summary>
/// Base of every lock manager integration test: gives access to the Garnet container shared by the test session.
/// </summary>
public abstract class LockManagerTest
{
    [ClassDataSource<GarnetFixture>(Shared = SharedType.PerTestSession)]
    public required GarnetFixture Fixture { get; init; }

    protected static string UniqueKey() => $"test-{Guid.NewGuid():N}";
}
