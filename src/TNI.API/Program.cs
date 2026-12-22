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

var builder = WebApplication.CreateBuilder(args);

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
    options.AddPolicy("auth-recovery", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(10),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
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

app.UseMiddleware<ApiExceptionHandlingMiddleware>();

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
 