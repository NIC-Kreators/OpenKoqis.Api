using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;

namespace OpenKoqis.Shared.HttpApi.Localization;

/// <summary>
/// DI registration helpers for module error localization catalogs.
/// </summary>
public static class ErrorLocalizationExtensions
{
    /// <summary>
    /// Registers <see cref="IStringLocalizer{TResource}"/> as an error localization source and ensures
    /// <see cref="ErrorLocalizer"/> is registered as a singleton.
    /// </summary>
    public static IServiceCollection AddErrorLocalization<TResource>(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddLocalization();
        services.AddSingleton<IStringLocalizer>(sp => sp.GetRequiredService<IStringLocalizer<TResource>>());
        services.TryAddSingleton<ErrorLocalizer>();

        return services;
    }
}
