using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using Microsoft.OpenApi.Models;
using Microsoft.IdentityModel.Tokens;
using TNI.Application;
using TNI.Infrastructure;
using TNI.API.Swagger;
using TNI.API.Validation;
using TNI.API.Middleware;
using TNI.API.Infrastructure;
using TNI.Application.Abstractions.Email;
using Microsoft.AspNetCore.HttpOverrides;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();

builder.Services.AddSingleton<AuthenticationEmailDeliveryQueue>();
builder.Services.AddSingleton<IAuthenticationEmailQueue>(sp =>
    sp.GetRequiredService<AuthenticationEmailDeliveryQueue>());
builder.Services.AddHostedService<AuthenticationEmailDeliveryWorker>();

builder.Services.AddCors(options =>
{
    var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    options.AddPolicy("TniFrontend", policy =>
        policy.WithOrigins(origins)
            .AllowAnyHeader()
            .AllowAnyMethod());
});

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

builder.Services.AddAuthorization();

var app = builder.Build();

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

app.Run();

namespace TNI.API.Validation
{
    public static class ApiValidationResponseFactory
    {
        public static IActionResult Create(ActionContext context)
        {
            var entries = context.ModelState
                .Where(entry => entry.Value?.Errors.Count > 0)
                .ToArray();
            var hasJsonPathError = entries.Any(entry =>
                entry.Key.StartsWith("$.", StringComparison.Ordinal));
            var errors = new Dictionary<string, List<string>>(
                StringComparer.OrdinalIgnoreCase);

            foreach (var entry in entries)
            {
                if (hasJsonPathError
                    && string.Equals(entry.Key, "command", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var key = NormalizeKey(entry.Key);
                if (!errors.TryGetValue(key, out var messages))
                {
                    messages = [];
                    errors[key] = messages;
                }

                foreach (var modelError in entry.Value!.Errors)
                {
                    messages.Add(FormatMessage(entry.Key, modelError.ErrorMessage));
                }
            }

            var problem = new ValidationProblemDetails(
                errors.ToDictionary(
                    error => error.Key,
                    error => error.Value.ToArray()))
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Request validation failed.",
                Detail = "Correct the fields listed in 'errors' and try again.",
                Instance = context.HttpContext.Request.Path
            };
            problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;

            return new BadRequestObjectResult(problem);
        }

        private static string NormalizeKey(string key)
        {
            if (key.StartsWith("$.", StringComparison.Ordinal))
            {
                return key[2..];
            }

            if (string.Equals(key, "command", StringComparison.OrdinalIgnoreCase))
            {
                return "body";
            }

            return string.IsNullOrWhiteSpace(key) ? "body" : key;
        }

        private static string FormatMessage(string key, string message)
        {
            if (key.StartsWith("$.", StringComparison.Ordinal))
            {
                var property = NormalizeKey(key);
                if (property.EndsWith("Date", StringComparison.OrdinalIgnoreCase))
                {
                    return "Enter a valid date in yyyy-MM-dd format (for example, 2026-12-10).";
                }

                return "Invalid value. Check the expected JSON type for this field.";
            }

            if (string.Equals(key, "command", StringComparison.OrdinalIgnoreCase))
            {
                return "A JSON request body is required.";
            }

            return string.IsNullOrWhiteSpace(message)
                ? "The value is invalid."
                : message;
        }
    }
}
 