namespace OpenKoqis.Humans.Infrastructure.IntegrationTests.Fixtures;

/// <summary>
/// Base of every Humans integration test: gives access to the containers shared by the test session.
/// </summary>
public abstract class HumansIntegrationTest
{
    [ClassDataSource<HumansInfrastructureFixture>(Shared = SharedType.PerTestSession)]
    public required HumansInfrastructureFixture Fixture { get; init; }
}
