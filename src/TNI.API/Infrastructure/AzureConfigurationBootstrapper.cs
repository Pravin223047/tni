using System.Security.Cryptography;
using Azure.Identity;
using Azure.Extensions.AspNetCore.Configuration.Secrets;
using Microsoft.Extensions.Configuration.AzureAppConfiguration;

namespace TNI.API.Infrastructure;

public sealed record AzureConfigurationSources(bool AppConfigurationLoaded, bool KeyVaultLoaded);

public static class AzureConfigurationBootstrapper
{
    public static IReadOnlyList<string> GetConfiguredSourceNames(IConfiguration configuration)
    {
        var sources = new List<string>();
        if (Uri.TryCreate(configuration["Azure:AppConfiguration:Endpoint"], UriKind.Absolute, out _))
            sources.Add("Azure App Configuration");
        if (Uri.TryCreate(configuration["Azure:KeyVault:VaultUri"], UriKind.Absolute, out _))
            sources.Add("Azure Key Vault");
        return sources;
    }

    public static AzureConfigurationSources AddSources(
        IConfigurationManager configuration,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(logger);

        var appConfigurationEndpoint = configuration["Azure:AppConfiguration:Endpoint"];
        var keyVaultUri = configuration["Azure:KeyVault:VaultUri"];
        var configuredSources = GetConfiguredSourceNames(configuration);
        if (configuredSources.Count == 0)
        {
            logger.LogWarning("Azure configuration sources are not configured. Using safe local non-secret defaults; Azure secrets are unavailable.");
            return new AzureConfigurationSources(false, false);
        }

        var credential = new DefaultAzureCredential();
        var appConfigurationLoaded = false;
        var keyVaultLoaded = false;

        if (Uri.TryCreate(appConfigurationEndpoint, UriKind.Absolute, out var appConfigurationUri))
        {
            try
            {
                configuration.AddAzureAppConfiguration(options =>
                    options.Connect(appConfigurationUri, credential)
                        .Select(KeyFilter.Any, LabelFilter.Null)
                        .ConfigureKeyVault(keyVault => keyVault.SetCredential(credential)));
                appConfigurationLoaded = true;
                logger.LogInformation("Configuration source loaded: Azure App Configuration. EndpointConfigured=true");
            }
            catch (Exception exception)
            {
                var correlationId = Guid.NewGuid().ToString("N");
                logger.LogError(
                    "Azure App Configuration could not be loaded. ExceptionType={ExceptionType} CorrelationId={CorrelationId}",
                    exception.GetType().Name, correlationId);
            }
        }

        if (Uri.TryCreate(keyVaultUri, UriKind.Absolute, out var vaultUri))
        {
            try
            {
                configuration.AddAzureKeyVault(vaultUri, credential);
                keyVaultLoaded = true;
                logger.LogInformation("Configuration source loaded: Azure Key Vault. VaultConfigured=true");
            }
            catch (Exception exception)
            {
                var correlationId = Guid.NewGuid().ToString("N");
                logger.LogError(
                    "Azure Key Vault could not be loaded. ExceptionType={ExceptionType} CorrelationId={CorrelationId}",
                    exception.GetType().Name, correlationId);
            }
        }

        if (!appConfigurationLoaded && !keyVaultLoaded)
            logger.LogWarning("No Azure configuration source could be loaded. Safe local defaults remain active; Azure secrets are unavailable.");

        return new AzureConfigurationSources(appConfigurationLoaded, keyVaultLoaded);
    }

    public static bool IsValidJwtSigningKey(string? key) =>
        !string.IsNullOrWhiteSpace(key) &&
        System.Text.Encoding.UTF8.GetByteCount(key) >= 32;

    private static string? GetKeyVaultSecretValue(
        IConfigurationManager configuration,
        string configurationKey)
    {
        if (configuration is not IConfigurationRoot configurationRoot)
            return null;

        foreach (var provider in configurationRoot.Providers
                     .OfType<AzureKeyVaultConfigurationProvider>().Reverse())
        {
            if (provider.TryGet(configurationKey, out var value))
                return value;
        }

        return null;
    }

    public static bool EnsureJwtSigningKey(
        IConfigurationManager configuration,
        IHostEnvironment environment,
        ILogger logger)
    {
        var keyVaultKey = GetKeyVaultSecretValue(configuration, "Jwt:SecretKey");
        if (IsValidJwtSigningKey(keyVaultKey))
            return true;

        if (environment.IsDevelopment())
        {
            var ephemeralKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:SecretKey"] = ephemeralKey
            });
            logger.LogWarning("Azure JWT signing secret is unavailable. Using an ephemeral development-only signing key; tokens will not survive an API restart.");
            return false;
        }

        var correlationId = Guid.NewGuid().ToString("N");
        logger.LogCritical(
            "Required Azure Key Vault configuration is unavailable or invalid. ConfigurationKey={ConfigurationKey} CorrelationId={CorrelationId}",
            "Jwt:SecretKey", correlationId);
        throw new InvalidOperationException(
            $"The required Azure Key Vault signing secret is unavailable or invalid. CorrelationId={correlationId}");
    }
}
