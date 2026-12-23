using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using TNI.API.Infrastructure;
using TNI.API.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using System.Net;
using TNI.Blazor.Models.Authentication;
using TNI.Application.Abstractions.Email;
using TNI.Blazor.Services.Authentication;

namespace TNI.API.Tests;

public sealed class AuthenticationFoundationDeliveryTests
{
    [Fact]
    public void FrontendOriginResolver_MapsLocalApiToLocalBlazor()
    {
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString("localhost", 5232);
        context.Request.Scheme = "http";

        var result = AuthenticationFrontendOriginResolver.Resolve(
            context.Request, new ConfigurationBuilder().Build());

        Assert.Equal("http://localhost:5205", result);
    }


    [Fact]
    public void FrontendOriginResolver_UsesConfiguredTrustedOriginForUnknownSwaggerHost()
    {
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString("api.internal.test", 5232);
        context.Request.Scheme = "https";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Verification:BaseUrl"] = "https://dmcpr466-5205.inc1.devtunnels.ms/"
            }).Build();

        var result = AuthenticationFrontendOriginResolver.Resolve(context.Request, configuration);

        Assert.Equal("https://dmcpr466-5205.inc1.devtunnels.ms", result);
    }

    [Fact]
    public void FrontendOriginResolver_UsesConfiguredCorsOriginWhenBaseUrlMissing()
    {
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString("api.internal.test", 5232);
        context.Request.Scheme = "https";
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Cors:AllowedOrigins:0"] = "http://localhost:5205",
                ["Cors:AllowedOrigins:1"] = "https://dmcpr466-5205.inc1.devtunnels.ms"
            }).Build();

        var result = AuthenticationFrontendOriginResolver.Resolve(context.Request, configuration);

        Assert.Equal("https://dmcpr466-5205.inc1.devtunnels.ms", result);
    }

    [Fact]
    public void FrontendOriginResolver_MapsDevTunnelApiToFrontend()
    {
        var context = new DefaultHttpContext();
        context.Request.Host = new HostString("dmcpr466-5232.inc1.devtunnels.ms");
        context.Request.Scheme = "https";

        var result = AuthenticationFrontendOriginResolver.Resolve(
            context.Request, new ConfigurationBuilder().Build());

        Assert.Equal("https://dmcpr466-5205.inc1.devtunnels.ms", result);
    }

    [Fact]
    public void ApiBaseAddressResolver_UsesExplicitTunnelApiOrigin()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["AppSettings:TunnelApiBaseUrl"] = "https://dmcpr466-5232.inc1.devtunnels.ms/"
            }).Build();

        var result = ApiBaseAddressResolver.Resolve(
            "https://dmcpr466-5205.inc1.devtunnels.ms/", config, false);

        Assert.Equal("https://dmcpr466-5232.inc1.devtunnels.ms/", result.ToString());
    }

    [Fact]
    public void ApiBaseAddressResolver_UsesTunnelWhenDevelopmentTunnelFlagEnabled()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["AppSettings:UseDevTunnel"] = "true",
                ["AppSettings:TunnelApiBaseUrl"] = "https://dmcpr466-5232.inc1.devtunnels.ms/"
            }).Build();

        var result = ApiBaseAddressResolver.Resolve("http://localhost:5205/", config, true);

        Assert.Equal("https://dmcpr466-5232.inc1.devtunnels.ms/", result.ToString());
    }

    [Fact]
    public void AuthenticationLinkBuilder_EncodesTokenAndUsesOrigin()
    {
        var id = Guid.NewGuid();
        var link = AuthenticationLinkBuilder.Build(
            "https://example.test/", "/reset-password", id, "token+with&symbols");

        Assert.StartsWith($"https://example.test/reset-password?userId={id}&token=", link);
        Assert.Contains("token%2Bwith%26symbols", link);
    }

    [Fact]
    public void AuthenticationEmailQueue_AcceptsMessage()
    {
        var queue = new AuthenticationEmailDeliveryQueue();
        var message = new AuthenticationEmailMessage(
            AuthenticationEmailKind.PasswordReset, "user@example.test",
            "https://example.test/reset", "trace-123");

        Assert.True(queue.TryEnqueue(message));
    }

    [Theory]
    [InlineData("Register")]
    [InlineData("ForgotPassword")]
    [InlineData("ResendVerification")]
    [InlineData("ResetPassword")]
    public void PublicAuthenticationActions_AreAnonymousAndRateLimited(string actionName)
    {
        var method = typeof(AuthController).GetMethod(actionName, BindingFlags.Instance | BindingFlags.Public);
        Assert.NotNull(method);
        Assert.NotNull(method!.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.NotNull(method.GetCustomAttribute<EnableRateLimitingAttribute>());
    }

    [Fact]
    public async Task AuthenticationEmailWorker_DeliversQueuedPasswordReset()
    {
        var queue = new AuthenticationEmailDeliveryQueue();
        var sender = new RecordingEmailSender();
        var services = new ServiceCollection();
        services.AddScoped<IEmailSender>(_ => sender);
        using var provider = services.BuildServiceProvider();
        var worker = new AuthenticationEmailDeliveryWorker(
            queue, provider.GetRequiredService<IServiceScopeFactory>(),
            new ConfigurationBuilder().Build(),
            NullLogger<AuthenticationEmailDeliveryWorker>.Instance);

        Assert.True(queue.TryEnqueue(new AuthenticationEmailMessage(
            AuthenticationEmailKind.PasswordReset, "recipient@example.test",
            "https://example.test/reset", "trace-worker")));

        await worker.StartAsync(CancellationToken.None);
        await sender.Delivered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await worker.StopAsync(CancellationToken.None);

        Assert.Equal("recipient@example.test", sender.Recipient);
    }

    [Fact]
    public async Task ForgotPassword_ReturnsGenericResponseForUnauthorizedApiResponse()
    {
        var service = CreateAuthApiService(HttpStatusCode.Unauthorized);
        var result = await service.ForgotPasswordAsync(new EmailRequest { Email = "test@example.test" });
        Assert.Contains("If an eligible account exists", result.Message);
    }

    [Fact]
    public async Task ForgotPassword_PreservesRateLimitResponse()
    {
        var service = CreateAuthApiService(HttpStatusCode.TooManyRequests);
        await Assert.ThrowsAsync<AuthenticationRateLimitedException>(() =>
            service.ForgotPasswordAsync(new EmailRequest { Email = "test@example.test" }));
    }

    private static AuthApiService CreateAuthApiService(HttpStatusCode statusCode)
    {
        var handler = new StubHandler(statusCode);
        var factory = new StubHttpClientFactory(handler);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["AppSettings:HttpBaseUrl"] = "http://localhost:5232/"
            }).Build();
        var environment = new StubWebHostEnvironment { EnvironmentName = "Development" };
        return new AuthApiService(factory, configuration, environment,
            NullLogger<AuthApiService>.Instance);
    }

    private sealed class StubHandler(HttpStatusCode statusCode) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(statusCode)
            {
                Content = new StringContent("{\"message\":\"request rejected\"}")
            });
    }

    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class StubWebHostEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "TNI.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = string.Empty;
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class RecordingEmailSender : IEmailSender
    {
        public TaskCompletionSource<bool> Delivered { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string? Recipient { get; private set; }

        public Task SendVerificationEmailAsync(string recipient, string verificationUrl, CancellationToken cancellationToken)
        {
            Recipient = recipient;
            Delivered.TrySetResult(true);
            return Task.CompletedTask;
        }

        public Task SendPasswordResetEmailAsync(string recipient, string resetUrl, CancellationToken cancellationToken)
        {
            Recipient = recipient;
            Delivered.TrySetResult(true);
            return Task.CompletedTask;
        }
    }
}
