using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using TNI.Blazor.Components;
using TNI.Blazor.Services.Authentication;
using TNI.Blazor.Services.Applications;
using TNI.Blazor.Services.Hr;
using TNI.Blazor.Services.Notifications;

using TNI.Blazor.Endpoints;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>{
    options.Cookie.Name = "TNI.Auth";
    options.Cookie.HttpOnly = true;
    // Local HTTP development must be able to round-trip the auth cookie.
    // Production remains HTTPS-only; SameAsRequest also keeps HTTPS Dev Tunnels secure.
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;

    options.LoginPath = "/login";
    options.AccessDeniedPath = "/access-denied";

    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    // Keep the browser cookie on the same absolute lifetime as the API JWT and server-side token cache.
    // No refresh endpoint exists yet, so sliding the cookie would outlive the JWT.
    options.SlidingExpiration = false;
});

// Persist cookie-encryption keys so an application restart does not invalidate
// otherwise-live authentication tickets. Configure a durable shared path in deployments.
var dataProtectionKeyPath = builder.Configuration["DataProtection:KeysPath"];
if (string.IsNullOrWhiteSpace(dataProtectionKeyPath))
    dataProtectionKeyPath = Path.Combine(builder.Environment.ContentRootPath, ".dataprotection-keys");
if (!string.IsNullOrWhiteSpace(dataProtectionKeyPath))
{
    Directory.CreateDirectory(dataProtectionKeyPath);
    builder.Services.AddDataProtection()
        .SetApplicationName("TNI.Intelligence")
        .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeyPath));
}


builder.Services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, HrAccessAuthorizationHandler>();
builder.Services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, ExactAdminAuthorizationHandler>();
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(TNI.Domain.Policies.TniAdminPolicy.HrAccessPolicy, policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new HrAccessRequirement()));
    // AdminTraining (and any future Admin page) authorizes with this
    // policy in the Blazor shell; without registration the router
    // throws "policy not found" and the page returns HTTP 500.
    options.AddPolicy(TNI.Domain.Policies.TniAdminPolicy.AuthorizationPolicy, policy =>
        policy.RequireAuthenticatedUser().AddRequirements(new ExactAdminRequirement()));
});
builder.Services.AddCascadingAuthenticationState();

builder.Services.AddHttpClient("TNI.API");

builder.Services.AddScoped<AuthApiService>();
builder.Services.AddScoped<SessionTokenAccessor>();
builder.Services.AddScoped<MyApplicationsService>();
builder.Services.AddScoped<TNI.Blazor.Services.Training.TrainingApplicationsService>();
builder.Services.AddScoped<HrClaimsService>();
builder.Services.AddScoped<TNI.Blazor.Services.Ai.ProfessionalRewriteService>();
builder.Services.AddScoped<ToastService>();
builder.Services.AddScoped<NotificationCenterState>();
builder.Services.AddScoped<TNI.Blazor.Services.Admin.PublicSettingsService>();

builder.Services.AddMemoryCache();

builder.Services.AddHttpClient<AuthenticatedApiClient>(

    (serviceProvider, client) =>

    {

        var configuration =

            serviceProvider.GetRequiredService<IConfiguration>();

        var environment =

            serviceProvider.GetRequiredService<IWebHostEnvironment>();

        var frontendUri = environment.IsDevelopment()
            ? "http://localhost:5205/"
            : configuration["AppSettings:FrontendBaseUrl"]
                ?? "https://dmcpr466-5205.inc1.devtunnels.ms/";
        client.Timeout = TimeSpan.FromSeconds(30);
        client.BaseAddress = ApiBaseAddressResolver.Resolve(
            frontendUri, configuration, environment.IsDevelopment());

    });

var app = builder.Build();

// Honor the reverse-proxy host/protocol used by Dev Tunnels before antiforgery
// and cookie authentication generate redirects or validate request origins.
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

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        return Task.CompletedTask;
    });
    await next();
});

app.UseAuthentication();
app.UseAuthorization();

app.UseAntiforgery();

app.MapAuthenticationEndpoints();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
