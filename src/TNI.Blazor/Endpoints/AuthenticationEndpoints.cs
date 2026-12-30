using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;

using Microsoft.AspNetCore.Authentication;

using Microsoft.AspNetCore.Authentication.Cookies;

using Microsoft.AspNetCore.Antiforgery;

using Microsoft.Extensions.Caching.Memory;

using TNI.Blazor.Models.Authentication;

using TNI.Blazor.Services.Authentication;

namespace TNI.Blazor.Endpoints;

public static class AuthenticationEndpoints

{

    private const string SessionKeyPrefix = "TNI:Session:";

    public static IEndpointRouteBuilder MapAuthenticationEndpoints(

        this IEndpointRouteBuilder endpoints)

    {

        endpoints.MapPost("/auth/session/login", LoginAsync);

        endpoints.MapPost("/auth/session/logout", LogoutAsync);

        endpoints.MapGet("/auth/session/expired", ExpiredSessionAsync)
            .AllowAnonymous();

        return endpoints;

    }

    private static string SafeReturnUrl(string? value) =>
        LocalReturnUrlPolicy.Validate(value);

    private static async Task<IResult> LoginAsync(

        HttpContext context,

        IAntiforgery antiforgery,

        AuthApiService authApiService,

        IMemoryCache cache)

    {

        try
        {
            await antiforgery.ValidateRequestAsync(context);
        }
        catch (AntiforgeryValidationException)
        {
            context.Response.Headers["Cache-Control"] = "no-store";
            var requestedReturnUrl = SafeReturnUrl(
                LocalReturnUrlPolicy.ReadQueryValue(context.Request.Query, "returnUrl"));
            return Results.Redirect(
                $"/login?securityTokenExpired=true&returnUrl={Uri.EscapeDataString(requestedReturnUrl)}");
        }

        var form = await context.Request.ReadFormAsync(

            context.RequestAborted);

        var email = form["Email"].ToString().Trim();

        var password = form["Password"].ToString();
        var returnUrl = SafeReturnUrl(LocalReturnUrlPolicy.ReadQueryValue(form, "ReturnUrl"));

        if (string.IsNullOrWhiteSpace(email) ||

            string.IsNullOrWhiteSpace(password))

        {

            return Results.Redirect("/login?error=invalid");

        }

        try

        {

            var response = await authApiService.LoginAsync(

                new LoginRequest

                {

                    Email = email,

                    Password = password

                },

                context.RequestAborted);

            if (string.IsNullOrWhiteSpace(response.AccessToken) ||

                string.IsNullOrWhiteSpace(response.UserId))

            {

                return Results.Redirect("/login?error=invalid");

            }

            // Bound the cookie, ticket and cache by the actual JWT expiry (maximum eight hours).
            var remainingLifetime = AccessTokenLifetime.GetRemainingLifetime(response.AccessToken);
            if (remainingLifetime <= TimeSpan.Zero)
                return Results.Redirect("/login?error=invalid");

            var sessionLifetime = remainingLifetime < TimeSpan.FromHours(8)
                ? remainingLifetime
                : TimeSpan.FromHours(8);
            var sessionId = Guid.NewGuid().ToString("N");
            cache.Set($"{SessionKeyPrefix}{sessionId}", response.AccessToken, sessionLifetime);

            var claims = new List<Claim>

            {

                new(

                    ClaimTypes.NameIdentifier,

                    response.UserId),

                new(

                    ClaimTypes.Name,

                    response.FullName),

                new(

                    ClaimTypes.Email,

                    response.Email),

                new(

                    "EmployeeId",

                    response.EmployeeId),

                new(

                    "TniSessionId",

                    sessionId),

                // Protected by the ASP.NET Core authentication ticket.
                // Fallback when the process-local cache entry is unavailable.
                new(
                    "TniAccessToken",

                    response.AccessToken)

            };

            foreach (var role in response.Roles.Distinct())

            {

                claims.Add(new Claim(ClaimTypes.Role, role));

            }

            var identity = new ClaimsIdentity(

                claims,

                CookieAuthenticationDefaults.AuthenticationScheme);

            var principal = new ClaimsPrincipal(identity);

            var properties = new AuthenticationProperties

            {

                IsPersistent = false,

                AllowRefresh = true,

                ExpiresUtc = DateTimeOffset.UtcNow.Add(sessionLifetime)

            };

            await context.SignInAsync(

                CookieAuthenticationDefaults.AuthenticationScheme,

                principal,

                properties);

            var isAdmin = string.Equals(response.Email, "admin.tni@yash.com", StringComparison.OrdinalIgnoreCase)
                && response.Roles.Contains("TniAdmin", StringComparer.OrdinalIgnoreCase);
            return Results.Redirect(isAdmin && returnUrl == "/dashboard" ? "/admin" : returnUrl);

        }

        catch (EmailUnconfirmedLoginException)
        {
            // This signal is returned only after the API has validated the password.
            return Results.Redirect("/login?verificationRequired=true");
        }
        catch (ApiRequestException exception)
        {
            // Keep the login outcome generic while preserving a safe support reference.
            var reference = Uri.EscapeDataString(exception.TraceId ?? context.TraceIdentifier);
            return Results.Redirect($"/login?error=invalid&referenceId={reference}");
        }
        catch (Exception exception)
        {
            context.RequestServices.GetRequiredService<ILoggerFactory>()
                .CreateLogger("TNI.Blazor.Authentication")
                .LogError(exception, "Login failed unexpectedly; generic response returned. TraceId={TraceId}",
                    context.TraceIdentifier);
            // Unknown email, incorrect password and unexpected failures remain generic.
            return Results.Redirect("/login?error=invalid");
        }

    }

    private static async Task<IResult> ExpiredSessionAsync(
        HttpContext context,
        IMemoryCache cache,
        string? returnUrl)
    {
        var sessionId = context.User.FindFirst("TniSessionId")?.Value;
        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            cache.Remove($"{SessionKeyPrefix}{sessionId}");
        }

        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        returnUrl = SafeReturnUrl(returnUrl);

        return Results.Redirect(
            $"/login?expired=true&returnUrl={Uri.EscapeDataString(returnUrl ?? "/dashboard")}");
    }

    private static async Task<IResult> LogoutAsync(

        HttpContext context,

        IAntiforgery antiforgery,

        IMemoryCache cache)

    {

        try
        {
            await antiforgery.ValidateRequestAsync(context);
        }
        catch (AntiforgeryValidationException)
        {
            // A stale logout form must not leave the old cookie active; otherwise
            // Login.razor immediately recognises the user and redirects away.
            var sessionIdOnInvalidForm = context.User.FindFirst("TniSessionId")?.Value;
            if (!string.IsNullOrWhiteSpace(sessionIdOnInvalidForm))
                cache.Remove($"{SessionKeyPrefix}{sessionIdOnInvalidForm}");

            await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            context.Response.Headers["Cache-Control"] = "no-store";
            return Results.Redirect("/login?securityTokenExpired=true");
        }

        var sessionId = context.User.FindFirst("TniSessionId")?.Value;

        if (!string.IsNullOrWhiteSpace(sessionId))

        {

            cache.Remove($"{SessionKeyPrefix}{sessionId}");

        }

        await context.SignOutAsync(

            CookieAuthenticationDefaults.AuthenticationScheme);

        return Results.Redirect("/login");

    }

}
 