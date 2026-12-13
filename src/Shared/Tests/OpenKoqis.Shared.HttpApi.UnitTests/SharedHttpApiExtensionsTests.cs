using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace OpenKoqis.Shared.HttpApi.UnitTests;

public class SharedHttpApiExtensionsTests
{
    private sealed record SampleRequest(string Name, IReadOnlyList<string> Items, string? Optional);

    [Test]
    public void ConfigureSharedSettings_EnablesRespectNullableAnnotations()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddSharedHttpApiSettings();
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;

        // Assert
        options.RespectNullableAnnotations.Should().BeTrue();
    }

    [Test]
    [Arguments("""{"name":"admin","items":null}""")]
    [Arguments("""{"name":null,"items":["a"]}""")]
    public void SerializerOptions_RejectsNullForNonNullableFields(string json)
    {
        // Arrange
        var services = new ServiceCollection().AddSharedHttpApiSettings();
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;

        // Act
        var act = () => JsonSerializer.Deserialize<SampleRequest>(json, options);

        // Assert
        act.Should().Throw<JsonException>();
    }

    [Test]
    public void SerializerOptions_AllowsOmittedOptionalProperty()
    {
        // Arrange
        var services = new ServiceCollection().AddSharedHttpApiSettings();
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;

        // Act
        var result = JsonSerializer.Deserialize<SampleRequest>("""{"name":"admin","items":["a"]}""", options);

        // Assert
        result.Should().NotBeNull();
        result!.Name.Should().Be("admin");
        result.Items.Should().Equal("a");
        result.Optional.Should().BeNull();
    }
}
