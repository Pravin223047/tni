using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using TNI.Blazor.Components;
using TNI.Blazor.Services.Authentication;
using TNI.Blazor.Services.Applications;
using TNI.Blazor.Services.Hr;

using TNI.Blazor.Endpoints;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>{
    options.Cookie.Name = "TNI.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;

    options.LoginPath = "/login";
    options.AccessDeniedPath = "/access-denied";

    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
});

builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();

builder.Services.AddHttpClient("TNI.API");

builder.Services.AddScoped<AuthApiService>();
builder.Services.AddScoped<SessionTokenAccessor>();
builder.Services.AddScoped<MyApplicationsService>();
builder.Services.AddScoped<HrClaimsService>();

builder.Services.AddMemoryCache();

builder.Services.AddHttpClient<AuthenticatedApiClient>(

    (serviceProvider, client) =>

    {

        var configuration =

            serviceProvider.GetRequiredService<IConfiguration>();

        var environment =

            serviceProvider.GetRequiredService<IWebHostEnvironment>();

        var settingName = environment.IsDevelopment()

            ? "AppSettings:HttpBaseUrl"

            : "AppSettings:HttpsBaseUrl";

        var expectedScheme = environment.IsDevelopment()

            ? Uri.UriSchemeHttp

            : Uri.UriSchemeHttps;

        var baseUrl = configuration[settingName];

        if (!Uri.TryCreate(

                baseUrl,

                UriKind.Absolute,

                out var baseAddress) ||

            baseAddress.Scheme != expectedScheme)

        {

            throw new InvalidOperationException(

                $"A valid {expectedScheme} API URL is required in {settingName}.");

        }

        client.BaseAddress = baseAddress;

    });

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();

app.UseAntiforgery();

app.MapAuthenticationEndpoints();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
