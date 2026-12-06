using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Core.Domain.Compatibility;

namespace AdvancedPCBuilder.Api;

/// <summary>
/// Registers the Core module (rules, engine, application services) in DI. This lives in the Api
/// project because Core has no package references, not even Microsoft.Extensions.DependencyInjection.
/// </summary>
public static class CoreServices
{
    public static IServiceCollection AddCore(
        this IServiceCollection services, PowerEstimates estimates, BuildGeneratorSettings generatorSettings)
    {
        // Global settings and stateless domain objects: one instance for the whole app.
        services.AddSingleton(estimates);
        services.AddSingleton(generatorSettings);
        services.AddSingleton<PowerCalculator>();

        // The engine with the rule list from Core (CompatibilityRules). A new rule is added there,
        // not here, so the application and the unit tests always run the same rules.
        services.AddSingleton(provider =>
        {
            var power = provider.GetRequiredService<PowerCalculator>();
            return new CompatibilityEngine(CompatibilityRules.CreateDefault(power), power);
        });

        // Application services use the tenant's catalog/repository (scoped), so they are scoped too.
        services.AddScoped<BuildResolver>();
        services.AddScoped<CompatibilityCheckService>();
        services.AddScoped<BuildService>();
        services.AddScoped<AuthService>();
        services.AddScoped<TenantSettingsService>();
        services.AddScoped<ComponentCatalogService>();
        services.AddScoped<BuildGeneratorService>();   // its IBuildSuggestionClient (Gemini) is registered in Program.cs

        return services;
    }
}
