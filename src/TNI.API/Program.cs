using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using Microsoft.OpenApi.Models;
using Microsoft.IdentityModel.Tokens;
using TNI.Application;
using TNI.Infrastructure;
using TNI.API.Swagger;
using TNI.API.Validation;
using TNI.API.Middleware;
using TNI.API.Endpoints;
using TNI.Application.Abstractions.Email;
using Microsoft.AspNetCore.HttpOverrides;
using TNI.API.Infrastructure;
using TNI.API.Authorization;
using Microsoft.AspNetCore.Authorization;
using TNI.Domain.Policies;
using Microsoft.EntityFrameworkCore;
using TNI.Infrastructure.Persistence.Context;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Console keeps the previous default Microsoft format (info:/warn:/fail:
// with the category on its own line), exactly as before. Serilog only adds
// the rolling file sink so background worker failures (claim report/mail
// dispatch) stay visible after the terminal is closed; writeToProviders
// forwards every event to the Microsoft console/debug providers above.
// Secrets and recipient addresses must never be logged.
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();

builder.Host.UseSerilog((context, services, loggerConfiguration) => loggerConfiguration
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
    .Enrich.WithProperty("Application", "TNI.API")
    .WriteTo.File(
        Path.Combine(AppContext.BaseDirectory, "logs", "tni-api-.log"),
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 14,
        shared: true,
        outputTemplate:
            "[{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} {Level:u3}] {SourceContext} {Message:lj}{NewLine}{Exception}"),
    writeToProviders: true);

using (var configurationLoggerFactory = LoggerFactory.Create(logging =>
{
    logging.AddConsole();
    logging.SetMinimumLevel(LogLevel.Information);
}))
{
    var configurationLogger = configurationLoggerFactory.CreateLogger("TNI.API.AzureConfiguration");
    var azureConfigurationSources = AzureConfigurationBootstrapper.AddSources(
        builder.Configuration, builder.Environment, configurationLogger);
    AzureConfigurationBootstrapper.EnsureJwtSigningKey(
        builder.Configuration, builder.Environment, configurationLogger,
        azureConfigurationSources.KeyVaultConfiguration);
}

builder.Services.AddSingleton<AuthenticationEmailDeliveryQueue>();
builder.Services.AddSingleton<TNI.API.Support.TniSaarthiChatQuota>();
builder.Services.AddSingleton<TNI.API.Support.TniSaarthiAnswerCache>();
builder.Services.AddSingleton<TNI.API.Support.TniSaarthiAiConcurrencyGate>();
builder.Services.AddSingleton<IAuthenticationEmailQueue>(sp =>
    sp.GetRequiredService<AuthenticationEmailDeliveryQueue>());
builder.Services.AddHostedService<AuthenticationEmailDeliveryWorker>();
builder.Services.AddSingleton<TrainingEmailDeliveryQueue>();
builder.Services.AddHostedService<TrainingEmailDeliveryWorker>();
builder.Services.AddHostedService<SponsorshipLifecycleWorker>();

builder.Services.AddCors(options =>
{
    var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    options.AddPolicy("TniFrontend", policy =>
        policy.WithOrigins(origins)
            .AllowAnyHeader()
            .AllowAnyMethod());
});

builder.Services.AddMemoryCache();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration, builder.Environment);
builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
    {
        // Canonical API wire format: enum values are camelCase strings.
        // Integer values remain accepted for backward compatibility.
        options.JsonSerializerOptions.Converters.Add(
            new System.Text.Json.Serialization.JsonStringEnumConverter(
                System.Text.Json.JsonNamingPolicy.CamelCase,
                allowIntegerValues: true));
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory =
            ApiValidationResponseFactory.Create;
    });
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = (rejected, _) =>
    {
        var context = rejected.HttpContext;
        var correlationId = context.Response.Headers["X-Correlation-ID"].FirstOrDefault()
            ?? context.Request.Headers["X-Correlation-ID"].FirstOrDefault()
            ?? System.Diagnostics.Activity.Current?.TraceId.ToString()
            ?? context.TraceIdentifier;
        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger("TNI.API.AuthenticationRateLimit");
        logger.LogWarning(
            "Authentication request rate limited. Path={Path} RemoteIpAvailable={RemoteIpAvailable} CorrelationId={CorrelationId}",
            context.Request.Path.Value,
            context.Connection.RemoteIpAddress is not null,
            correlationId);
        context.Response.Headers["X-Correlation-ID"] = correlationId;
        return ValueTask.CompletedTask;
    };
    static FixedWindowRateLimiterOptions Window(int permits, int minutes) => new()
    {
        PermitLimit = permits, Window = TimeSpan.FromMinutes(minutes),
        QueueLimit = 0, AutoReplenishment = true
    };
    options.AddPolicy("auth-recovery", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => Window(10, 10)));
    options.AddPolicy("auth-registration", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => Window(5, 60)));
    options.AddPolicy("auth-login", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => Window(10, 5)));
    options.AddPolicy("auth-verification", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => Window(10, 10)));
    options.AddPolicy("support-ai", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => Window(12, 10)));
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Paste the JWT access token here. Do not include the 'Bearer ' prefix."
    });
    options.OperationFilter<BearerAuthorizationOperationFilter>();
});

var jwtSecret = builder.Configuration["Jwt:SecretKey"]
    ?? throw new InvalidOperationException(
        "JWT signing key is not configured.");

var jwtKey = Encoding.UTF8.GetBytes(jwtSecret);

if (jwtKey.Length < 32)
{
    throw new InvalidOperationException(
        "JWT signing key must contain at least 32 bytes.");
}

var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException("JWT issuer is missing.");

var jwtAudience = builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException("JWT audience is missing.");

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme =
            JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme =
            JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtIssuer,
            ValidateAudience = true,
            ValidAudience = jwtAudience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(jwtKey),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = System.Security.Claims.ClaimTypes.Name,
            RoleClaimType = System.Security.Claims.ClaimTypes.Role
        };
    });

builder.Services.AddSingleton<IAuthorizationHandler, TniAdminAuthorizationHandler>();
builder.Services.AddSingleton<IAuthorizationHandler, HrAccessAuthorizationHandler>();
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(TniAdminPolicy.AuthorizationPolicy, policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new TniAdminRequirement()));
    options.AddPolicy(TniAdminPolicy.HrAccessPolicy, policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new HrAccessRequirement()));
    // Default-deny: every endpoint requires authentication unless it
    // explicitly opts out with AllowAnonymous (auth + support ask/chat).
    options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser().Build();
});

var app = builder.Build();

// Make a missing database migration visible at startup instead of failing
// later as "Invalid column name" inside HR claim details / workers. This
// only reports; applying migrations stays an explicit operator command.
try
{
    using var migrationScope = app.Services.CreateScope();
    var migrationDb = migrationScope.ServiceProvider
        .GetRequiredService<TNIIntelligenceDbContext>();
    using var migrationTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    var pendingMigrations = (await migrationDb.Database
        .GetPendingMigrationsAsync(migrationTimeout.Token)).ToArray();
    if (pendingMigrations.Length > 0)
        app.Logger.LogWarning(
            "Database migration pending: {PendingMigrations}. Stop the API and run: " +
            "dotnet ef database update --project src/TNI.Infrastructure " +
            "--startup-project src/TNI.API --context TNIIntelligenceDbContext",
            string.Join(", ", pendingMigrations));
}
catch (Exception migrationCheckException)
{
    app.Logger.LogError(migrationCheckException,
        "Database migration check failed at startup. Claim pages may fail until " +
        "the database is reachable and migrations are applied with: " +
        "dotnet ef database update --project src/TNI.Infrastructure " +
        "--startup-project src/TNI.API --context TNIIntelligenceDbContext");
}

if (app.Environment.IsDevelopment())
{
    var forwardedOptions = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedFor |
                           ForwardedHeaders.XForwardedProto |
                           ForwardedHeaders.XForwardedHost,
        ForwardLimit = 2
    };
    forwardedOptions.KnownNetworks.Clear();
    forwardedOptions.KnownProxies.Clear();
    app.UseForwardedHeaders(forwardedOptions);
}

app.UseRouting();
// Security headers + no-store on authenticated API data (claim details,
// documents, reports must never sit in a shared cache).
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        if (context.User.Identity?.IsAuthenticated == true)
            headers["Cache-Control"] = "no-store";
        return Task.CompletedTask;
    });
    await next();
});
app.UseMiddleware<ApiExceptionHandlingMiddleware>();
app.UseCors("TniFrontend");

// Log endpoint reachability and completion without request bodies, query strings or PII.
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/auth"))
    {
        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger("TNI.API.AuthenticationHttp");
        context.Response.OnStarting(() =>
        {
            if (!context.Response.Headers.ContainsKey("X-Correlation-ID"))
            {
                context.Response.Headers["X-Correlation-ID"] =
                    context.Request.Headers["X-Correlation-ID"].FirstOrDefault()
                    ?? System.Diagnostics.Activity.Current?.TraceId.ToString()
                    ?? context.TraceIdentifier;
            }
            return Task.CompletedTask;
        });
        var correlationId = context.Response.Headers["X-Correlation-ID"].FirstOrDefault()
            ?? context.Request.Headers["X-Correlation-ID"].FirstOrDefault()
            ?? System.Diagnostics.Activity.Current?.TraceId.ToString()
            ?? context.TraceIdentifier;
        logger.LogInformation("Authentication API request received. Method={Method} Path={Path} CorrelationId={CorrelationId}",
            context.Request.Method, context.Request.Path.Value, correlationId);
        try { await next(); }
        finally
        {
            logger.LogInformation("Authentication API request completed. StatusCode={StatusCode} CorrelationId={CorrelationId}",
                context.Response.StatusCode,
                context.Response.Headers["X-Correlation-ID"].FirstOrDefault() ?? correlationId);
        }
    }
    else await next();
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.MapTniSupportEndpoints();
app.MapTniAiEndpoints();

app.Run();
