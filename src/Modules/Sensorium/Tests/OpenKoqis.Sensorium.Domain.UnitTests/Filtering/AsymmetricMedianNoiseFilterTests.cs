using AwesomeAssertions;
using OpenKoqis.Sensorium.Domain.Filtering;
using OpenKoqis.Sensorium.Domain.Telemetry;

namespace OpenKoqis.Sensorium.Domain.UnitTests.Filtering;

public class AsymmetricMedianNoiseFilterTests
{
    private static FillLevel Fl(int v) => FillLevel.Create(v).Value;

    [Test]
    public void Evaluate_UpwardSpike_IsRejected()
    {
        // Arrange: 50, 51, 50 -> spike 95 -> normal 52
        var filter = new AsymmetricMedianNoiseFilter();
        var window = new ReadingWindow(3);
        filter.Evaluate(window, Fl(50));
        filter.Evaluate(window, Fl(51));
        filter.Evaluate(window, Fl(50));

        // Act
        var spike = filter.Evaluate(window, Fl(95));
        var next = filter.Evaluate(window, Fl(52));

        // Assert
        spike.Should().Be(NoiseFilterDecision.RejectedSpike);
        next.Should().Be(NoiseFilterDecision.Accepted);
    }

    [Test]
    public void Evaluate_SustainedCleaningDrop_PassesThroughAndResetsBaseline()
    {
        // Arrange: 80, 81, 80 -> drop 10 -> confirms at 12
        var filter = new AsymmetricMedianNoiseFilter();
        var window = new ReadingWindow(3);
        filter.Evaluate(window, Fl(80));
        filter.Evaluate(window, Fl(81));
        filter.Evaluate(window, Fl(80));

        // Act
        var firstDrop = filter.Evaluate(window, Fl(10));
        var confirmedDrop = filter.Evaluate(window, Fl(12));
        var afterCleaning = filter.Evaluate(window, Fl(14));

        // Assert
        firstDrop.Should().Be(NoiseFilterDecision.RejectedSpike);
        confirmedDrop.Should().Be(NoiseFilterDecision.AcceptedCleaningDrop);
        afterCleaning.Should().Be(NoiseFilterDecision.Accepted);
    }
}
