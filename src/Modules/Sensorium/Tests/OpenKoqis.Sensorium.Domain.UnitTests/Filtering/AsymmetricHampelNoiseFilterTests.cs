using AwesomeAssertions;
using OpenKoqis.Sensorium.Domain.Filtering;
using OpenKoqis.Sensorium.Domain.Telemetry;

namespace OpenKoqis.Sensorium.Domain.UnitTests.Filtering;

public class AsymmetricHampelNoiseFilterTests
{
    private static FillLevel Fl(int v) => FillLevel.Create(v).Value;

    [Test]
    public void Evaluate_DuringWarmUp_AcceptsAllReadings()
    {
        // Arrange
        var filter = new AsymmetricHampelNoiseFilter();
        var window = new ReadingWindow(5);

        // Act & Assert
        filter.Evaluate(window, Fl(50)).Should().Be(NoiseFilterDecision.Accepted);
        filter.Evaluate(window, Fl(51)).Should().Be(NoiseFilterDecision.Accepted);
        filter.Evaluate(window, Fl(52)).Should().Be(NoiseFilterDecision.Accepted);
        window.Count.Should().Be(3);
    }

    [Test]
    public void Evaluate_UpwardSpike_IsRejectedWithoutPollutingWindow()
    {
        // Arrange: 50, 51, 50 -> spike 95 -> normal 52
        var filter = new AsymmetricHampelNoiseFilter();
        var window = new ReadingWindow(5);
        filter.Evaluate(window, Fl(50));
        filter.Evaluate(window, Fl(51));
        filter.Evaluate(window, Fl(50));

        // Act
        var spikeDecision = filter.Evaluate(window, Fl(95));
        var nextDecision = filter.Evaluate(window, Fl(52));

        // Assert
        spikeDecision.Should().Be(NoiseFilterDecision.RejectedSpike);
        nextDecision.Should().Be(NoiseFilterDecision.Accepted);
        window.Count.Should().Be(4);
    }

    [Test]
    public void Evaluate_ConstantBaseline_RejectsUpwardSpikeUsingMinSigma()
    {
        // Arrange: 50, 50, 50 (MAD = 0) -> spike 98 -> normal 50
        var filter = new AsymmetricHampelNoiseFilter();
        var window = new ReadingWindow(5);
        filter.Evaluate(window, Fl(50));
        filter.Evaluate(window, Fl(50));
        filter.Evaluate(window, Fl(50));

        // Act
        var spikeDecision = filter.Evaluate(window, Fl(98));
        var nextDecision = filter.Evaluate(window, Fl(50));

        // Assert
        spikeDecision.Should().Be(NoiseFilterDecision.RejectedSpike);
        nextDecision.Should().Be(NoiseFilterDecision.Accepted);
    }

    [Test]
    public void Evaluate_SustainedCleaningDrop_PassesThroughAndResetsBaseline()
    {
        // Arrange: 80, 81, 80 -> drop 10 (pending) -> confirms at 12 (cleaning!) -> normal 14
        var filter = new AsymmetricHampelNoiseFilter();
        var window = new ReadingWindow(5);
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

    [Test]
    public void Evaluate_SingleDownwardGlitchThatBouncesBack_IsSuppressed()
    {
        // Arrange: 80, 81, 80 -> glitch 10 -> bounces back to 81
        var filter = new AsymmetricHampelNoiseFilter();
        var window = new ReadingWindow(5);
        filter.Evaluate(window, Fl(80));
        filter.Evaluate(window, Fl(81));
        filter.Evaluate(window, Fl(80));

        // Act
        var glitch = filter.Evaluate(window, Fl(10));
        var recovery = filter.Evaluate(window, Fl(81));

        // Assert
        glitch.Should().Be(NoiseFilterDecision.RejectedSpike);
        recovery.Should().Be(NoiseFilterDecision.Accepted);
        window.PendingDrop.Should().BeNull();
    }
}
