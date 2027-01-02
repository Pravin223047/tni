using System.Diagnostics;
using System.Security.Cryptography;
using Azure.Core;
using Azure.Extensions.AspNetCore.Configuration.Secrets;
using Azure.Identity;
using Azure.Security.KeyVault.Secrets;
using Microsoft.Extensions.Configuration.AzureAppConfiguration;

namespace TNI.API.Infrastructure;

public sealed record AzureConfigurationSources(
    bool AppConfigurationLoaded,
    bool KeyVaultLoaded,
    int AppConfigurationKeyCount,
    int KeyVaultKeyCount,
    long AppConfigurationDurationMilliseconds,
    long KeyVaultDurationMilliseconds,
    IConfigurationRoot? KeyVaultConfiguration)
{
    public bool AllRequiredSourcesLoaded => AppConfigurationLoaded && KeyVaultLoaded;
}

public static class AzureConfigurationBootstrapper
{
    // Azure CLI token acquisition can take longer on a cold local session.
    private static readonly TimeSpan CredentialProcessTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan AzureRequestTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan AppConfigurationStartupTimeout = TimeSpan.FromSeconds(45);
    private const int AzureRetryCount = 2;
    private static readonly TimeSpan AzureRetryDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan AzureRetryMaxDelay = TimeSpan.FromSeconds(3);
    private static readonly (string SecretName, string ConfigurationKey)[] RequiredKeyVaultSecrets =
    [
        ("Jwt--SecretKey", "Jwt:SecretKey"),
        ("EmailSettings--Password", "EmailSettings:Password"),
        ("EmailSettings--SenderEmail", "EmailSettings:SenderEmail"),
        ("Identity--InitialAdminEmail", "Identity:InitialAdminEmail")
    ];

    // Canonical App Configuration keys are the existing code keys:
    // Jwt:Issuer, Jwt:Audience;
    // EmailSettings:SmtpServer, EmailSettings:SmtpPort, EmailSettings:SenderName,
    // EmailSettings:UseStartTLS (Password and SenderEmail must be Key Vault references);
    // StructuredDocumentModel:Enabled, Provider, Endpoint, DeploymentName;
    // Authentication:AllowedEmailDomain, RequiredEmailVerification,
    // VerificationTokenExpiryMinutes;
    // ReportDispatch:Enabled, PollIntervalSeconds, MaxAttempts,
    // InitialRetryDelaySeconds, MaxRetryDelaySeconds, ProcessingLeaseMinutes;
    // ReportEmail:MaxAttachmentBytes, HrEmail, HrRoleName;
    // AzureBlobStorage:AccountName, ContainerName, ConnectionString;
    // AllowedHosts, Cors:AllowedOrigins:0...N, Verification:BaseUrl.
    // Identity:InitialAdminEmail is loaded from Key Vault (or an App Configuration
    // Key Vault reference), never as a plain App Configuration value.
    // Bootstrap keys AppConfiguration:Enabled, KeyVault:Uri,
    // Azure:AppConfiguration:Endpoint and Azure:KeyVault:VaultUri are intentionally
    // not selected: the endpoint used to connect must come from appsettings/environment,
    // never from the remote store being connected to.
    // Key Vault secret names use the standard '--' hierarchy:
    // Jwt--SecretKey, EmailSettings--Password, EmailSettings--SenderEmail,
    // Identity--InitialAdminEmail. Values are never logged or stored in this project.
    private static readonly string[] AppConfigurationSelectors =
    [
        "Jwt:Issuer",
        "Jwt:Audience",
        "EmailSettings:SmtpServer",
        "EmailSettings:SmtpHost",
        "EmailSettings:SmtpPort",
        "EmailSettings:SenderName",
        "EmailSettings:FromName",
        "EmailSettings:UseStartTLS",
        "SponsorshipAcknowledgement:PollIntervalSeconds",
        "EmailSettings:AcknowledgementMailbox",
        "EmailSettings:ImapUseSsl",
        "EmailSettings:ImapPort",
        "EmailSettings:ImapServer",
        "EmailSettings:Password",
        "EmailSettings:SenderEmail",
        "StructuredDocumentModel:*",
        "OpenAI:*",
        "Authentication:*",
        "ReportDispatch:*",
        "ReportEmail:*",
        "AzureBlobStorage:*",
        "AllowedHosts",
        "Cors:AllowedOrigins:*",
        "Verification:BaseUrl",
        "App:PublicBaseUrl",
        "ReportEmail:HrEmail"
    ];

    public static IReadOnlyList<string> GetConfiguredSourceNames(IConfiguration configuration)
    {
        var sources = new List<string>();
        if (Uri.TryCreate(configuration["Azure:AppConfiguration:Endpoint"], UriKind.Absolute, out _))
            sources.Add("Azure App Configuration");
        if (Uri.TryCreate(configuration["Azure:KeyVault:VaultUri"], UriKind.Absolute, out _))
            sources.Add("Azure Key Vault");
        return sources;
    }

    public static string GetCredentialType(IHostEnvironment environment) =>
        environment.IsDevelopment()
            ? nameof(AzureCliCredential)
            : nameof(ManagedIdentityCredential);

    public static TokenCredential CreateCredential(IHostEnvironment environment)
    {
        if (environment.IsDevelopment())
        {
            var options = new AzureCliCredentialOptions
            {
                ProcessTimeout = CredentialProcessTimeout
            };
            ConfigureRetry(options.Retry);
            return new AzureCliCredential(options);
        }

        var managedIdentityOptions = new ManagedIdentityCredentialOptions();
        ConfigureRetry(managedIdentityOptions.Retry);
        return new ManagedIdentityCredential(managedIdentityOptions);
    }

    private static void ConfigureRetry(RetryOptions retry)
    {
        retry.MaxRetries = AzureRetryCount;
        retry.Delay = AzureRetryDelay;
        retry.MaxDelay = AzureRetryMaxDelay;
        retry.Mode = RetryMode.Exponential;
        retry.NetworkTimeout = AzureRequestTimeout;
    }

    public static IReadOnlyDictionary<string, string?> GetLegacyAliasValues(
        IConfiguration appConfiguration)
    {
        var aliases = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (legacyKey, canonicalKey) in new[]
        {
            ("EmailSettings:SmtpHost", "EmailSettings:SmtpServer"),
            ("EmailSettings:FromName", "EmailSettings:SenderName"),
            ("OpenAI:Enabled", "StructuredDocumentModel:Enabled"),
            ("OpenAI:Provider", "StructuredDocumentModel:Provider"),
            ("OpenAI:Endpoint", "StructuredDocumentModel:Endpoint"),
            ("OpenAI:DeploymentName", "StructuredDocumentModel:DeploymentName")
        })
        {
            // A canonical value always wins when both forms exist in the store.
            if (appConfiguration[canonicalKey] is null &&
                appConfiguration[legacyKey] is { } legacyValue)
            {
                aliases[canonicalKey] = legacyValue;
            }
        }

        return aliases;
    }

    public static bool IsValidJwtSigningKey(string? key) =>
        !string.IsNullOrWhiteSpace(key) &&
        System.Text.Encoding.UTF8.GetByteCount(key) >= 32;

    public static AzureConfigurationSources AddSources(
        IConfigurationManager configuration,
        IHostEnvironment environment,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(logger);

        var appConfigurationEndpoint = configuration["Azure:AppConfiguration:Endpoint"];
        var keyVaultUri = configuration["Azure:KeyVault:VaultUri"];
        var credential = CreateCredential(environment);
        var credentialType = GetCredentialType(environment);

        logger.LogInformation(
            "Azure configuration authentication selected. CredentialType={CredentialType} AppConfigurationKeySelectors={AppConfigurationKeySelectors} KeyVaultSecretNames={KeyVaultSecretNames}",
            credentialType,
            string.Join(";", AppConfigurationSelectors),
            string.Join(";", RequiredKeyVaultSecrets.Select(secret => secret.SecretName)));

        var appConfigurationLoaded = false;
        var keyVaultLoaded = false;
        var appConfigurationKeyCount = 0;
        var keyVaultKeyCount = 0;
        long appConfigurationDuration = 0;
        long keyVaultDuration = 0;
        IConfigurationRoot? keyVaultConfiguration = null;

        if (Uri.TryCreate(appConfigurationEndpoint, UriKind.Absolute, out var appConfigurationUri))
        {
            var stopwatch = Stopwatch.StartNew();
            try
            {
                var appConfigurationBuilder = new ConfigurationBuilder();
                appConfigurationBuilder.AddAzureAppConfiguration(options =>
                {
                    options.Connect(appConfigurationUri, credential)
                        .Select(AppConfigurationSelectors[0]);
                    foreach (var selector in AppConfigurationSelectors.Skip(1))
                        options.Select(selector);

                    options.ConfigureClientOptions(clientOptions =>
                    {
                        ConfigureRetry(clientOptions.Retry);
                    });
                    options.ConfigureStartupOptions(startupOptions =>
                        startupOptions.Timeout = AppConfigurationStartupTimeout);
                    options.ConfigureKeyVault(keyVault =>
                        keyVault.SetCredential(credential));
                });

                // Build forces the provider's initial remote Load() here, inside this try/catch.
                var loadedConfiguration = appConfigurationBuilder.Build();
                appConfigurationKeyCount = CountLoadedKeys(loadedConfiguration);
                if (appConfigurationKeyCount == 0)
                    throw new InvalidOperationException("Azure App Configuration returned no selected settings.");

                configuration.AddConfiguration(loadedConfiguration);
                var legacyAliases = GetLegacyAliasValues(loadedConfiguration);
                if (legacyAliases.Count > 0)
                    configuration.AddInMemoryCollection(legacyAliases);
                appConfigurationLoaded = true;
                stopwatch.Stop();
                appConfigurationDuration = stopwatch.ElapsedMilliseconds;
                logger.LogInformation(
                    "Azure configuration source loaded. Source={Source} KeyCount={KeyCount} CredentialType={CredentialType} DurationMs={DurationMs}",
                    "Azure App Configuration", appConfigurationKeyCount, credentialType,
                    appConfigurationDuration);
            }
            catch (Exception exception)
            {
                stopwatch.Stop();
                appConfigurationDuration = stopwatch.ElapsedMilliseconds;
                var correlationId = Guid.NewGuid().ToString("N");
                logger.LogError(
                    "Azure configuration source failed. Source={Source} ExceptionType={ExceptionType} KeyCount={KeyCount} DurationMs={DurationMs} CorrelationId={CorrelationId}",
                    "Azure App Configuration", exception.GetType().Name,
                    appConfigurationKeyCount, appConfigurationDuration, correlationId);
            }
        }
        else
        {
            logger.LogWarning(
                "Azure configuration source is not configured. Source={Source}",
                "Azure App Configuration");
        }

        if (Uri.TryCreate(keyVaultUri, UriKind.Absolute, out var vaultUri))
        {
            var stopwatch = Stopwatch.StartNew();
            try
            {
                var secretClientOptions = new SecretClientOptions();
                ConfigureRetry(secretClientOptions.Retry);
                var secretClient = new SecretClient(vaultUri, credential, secretClientOptions);

                var keyVaultBuilder = new ConfigurationBuilder();
                keyVaultBuilder.AddAzureKeyVault(secretClient, new KeyVaultSecretManager());
                // Build forces Key Vault enumeration and secret loading inside this try/catch.
                keyVaultConfiguration = keyVaultBuilder.Build();
                keyVaultKeyCount = CountLoadedKeys(keyVaultConfiguration);
                var missingSecretNames = RequiredKeyVaultSecrets
                    .Where(secret => string.IsNullOrWhiteSpace(
                        GetKeyVaultSecretValue(keyVaultConfiguration, secret.ConfigurationKey)))
                    .Select(secret => secret.SecretName)
                    .ToArray();
                if (missingSecretNames.Length > 0)
                    throw new MissingKeyVaultSecretsException(missingSecretNames);

                configuration.AddConfiguration(keyVaultConfiguration);
                keyVaultLoaded = true;
                stopwatch.Stop();
                keyVaultDuration = stopwatch.ElapsedMilliseconds;
                logger.LogInformation(
                    "Azure configuration source loaded. Source={Source} KeyCount={KeyCount} CredentialType={CredentialType} DurationMs={DurationMs}",
                    "Azure Key Vault", keyVaultKeyCount, credentialType, keyVaultDuration);
            }
            catch (MissingKeyVaultSecretsException exception)
            {
                stopwatch.Stop();
                keyVaultDuration = stopwatch.ElapsedMilliseconds;
                keyVaultConfiguration = null;
                var correlationId = Guid.NewGuid().ToString("N");
                logger.LogError(
                    "Azure configuration source failed validation. Source={Source} KeyCount={KeyCount} MissingSecretNames={MissingSecretNames} DurationMs={DurationMs} CorrelationId={CorrelationId}",
                    "Azure Key Vault", keyVaultKeyCount,
                    string.Join(";", exception.SecretNames), keyVaultDuration, correlationId);
            }
            catch (Exception exception)
            {
                stopwatch.Stop();
                keyVaultDuration = stopwatch.ElapsedMilliseconds;
                keyVaultConfiguration = null;
                var correlationId = Guid.NewGuid().ToString("N");
                logger.LogError(
                    "Azure configuration source failed. Source={Source} ExceptionType={ExceptionType} KeyCount={KeyCount} DurationMs={DurationMs} CorrelationId={CorrelationId}",
                    "Azure Key Vault", exception.GetType().Name,
                    keyVaultKeyCount, keyVaultDuration, correlationId);
            }
        }
        else
        {
            logger.LogWarning(
                "Azure configuration source is not configured. Source={Source}",
                "Azure Key Vault");
        }

        if (!appConfigurationLoaded || !keyVaultLoaded)
        {
            var correlationId = Guid.NewGuid().ToString("N");
            if (environment.IsDevelopment())
            {
                logger.LogWarning(
                    "Azure configuration is incomplete. Local non-secret defaults remain active; Azure configuration is NOT considered loaded. AppConfigurationLoaded={AppConfigurationLoaded} AppConfigurationKeyCount={AppConfigurationKeyCount} KeyVaultLoaded={KeyVaultLoaded} KeyVaultKeyCount={KeyVaultKeyCount} CredentialType={CredentialType} CorrelationId={CorrelationId}",
                    appConfigurationLoaded, appConfigurationKeyCount,
                    keyVaultLoaded, keyVaultKeyCount, credentialType, correlationId);
            }
            else
            {
                logger.LogCritical(
                    "Required Azure configuration sources are unavailable. AppConfigurationLoaded={AppConfigurationLoaded} KeyVaultLoaded={KeyVaultLoaded} CredentialType={CredentialType} CorrelationId={CorrelationId}",
                    appConfigurationLoaded, keyVaultLoaded, credentialType, correlationId);
                throw new InvalidOperationException(
                    $"Required Azure configuration sources could not be loaded. CorrelationId={correlationId}");
            }
        }

        return new AzureConfigurationSources(
            appConfigurationLoaded,
            keyVaultLoaded,
            appConfigurationKeyCount,
            keyVaultKeyCount,
            appConfigurationDuration,
            keyVaultDuration,
            keyVaultConfiguration);
    }

    private static int CountLoadedKeys(IConfiguration configuration) =>
        configuration.AsEnumerable().Count(setting => setting.Value is not null);

    private sealed class MissingKeyVaultSecretsException(
        IReadOnlyList<string> secretNames) : InvalidOperationException
    {
        public IReadOnlyList<string> SecretNames { get; } = secretNames;
    }

    public static bool EnsureJwtSigningKey(
        IConfigurationManager configuration,
        IHostEnvironment environment,
        ILogger logger,
        IConfigurationRoot? keyVaultConfiguration)
    {
        var keyVaultKey = GetKeyVaultSecretValue(keyVaultConfiguration, "Jwt:SecretKey");
        if (IsValidJwtSigningKey(keyVaultKey))
            return true;

        if (environment.IsDevelopment())
        {
            var ephemeralKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:SecretKey"] = ephemeralKey
            });
            logger.LogWarning(
                "Azure JWT signing secret is unavailable. Using an ephemeral development-only signing key; tokens will not survive an API restart.");
            return false;
        }

        var correlationId = Guid.NewGuid().ToString("N");
        logger.LogCritical(
            "Required Azure Key Vault signing secret is unavailable or invalid. ConfigurationKey={ConfigurationKey} CorrelationId={CorrelationId}",
            "Jwt:SecretKey", correlationId);
        throw new InvalidOperationException(
            $"The required Azure Key Vault signing secret is unavailable or invalid. CorrelationId={correlationId}");
    }

    private static string? GetKeyVaultSecretValue(
        IConfigurationRoot? keyVaultConfiguration,
        string configurationKey)
    {
        if (keyVaultConfiguration is null)
            return null;

        foreach (var provider in keyVaultConfiguration.Providers
                     .OfType<AzureKeyVaultConfigurationProvider>().Reverse())
        {
            if (provider.TryGet(configurationKey, out var value))
                return value;
        }

        return null;
    }
}
