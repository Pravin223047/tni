using System.Reflection;
using MediatR;
using TNI.Application.Abstractions.Identity;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Policy;
using TNI.Application.Features.Assessment.Events;
using TNI.Application.Features.Assessment.Services;
using TNI.Application.Features.Policy.Models;
using TNI.Domain.Entities;
using Xunit;

namespace TNI.Application.Tests.Features.Assessment;

public sealed class ApplicationAssessmentServiceEntryPointTests
{
    [Fact]
    public async Task AssessAsync_RejectsApplicationOwnedByAnotherEmployee()
    {
        var app = CreateApplication(Guid.NewGuid(), "EMP-100");
        var current = new StubCurrentEmployeeService(new CurrentEmployee(Guid.NewGuid(), "EMP-200"));
        var appRepo = Proxy<ITniApplicationRepository>((method, _) => method.Name == "GetByIdAsync" ? app : null);
        var service = CreateService(appRepo, current, new CapturingPublisher());

        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.AssessAsync(app.Id));
        Assert.Equal(1, current.Calls);
    }

    [Fact]
    public async Task AssessAsSystemAsync_AssessesUsingApplicationEmployeeId_WithoutCurrentEmployeeContext()
    {
        var app = CreateApplication(Guid.NewGuid(), "EMP-100");
        var current = new StubCurrentEmployeeService(null, throwIfCalled: true);
        var appRepo = Proxy<ITniApplicationRepository>((method, _) => method.Name == "GetByIdAsync" ? app : null);
        var assessmentRepo = Proxy<ITniApplicationAssessmentRepository>((method, args) =>
            method.Name == "GetByFingerprintAsync" ? null : method.Name == "AddOrGetExistingAsync" ? args![0] : null);
        var publisher = new CapturingPublisher();
        var service = CreateService(appRepo, current, publisher, assessmentRepo);

        var result = await service.AssessAsSystemAsync(app.Id, "corr-3a1-001");

        Assert.Equal(app.EmployeeId, result.EmployeeId);
        Assert.Equal(0, current.Calls);
        var notification = Assert.IsType<AssessmentCompletedNotification>(Assert.Single(publisher.Notifications));
        Assert.Equal("System", notification.ActorRole);
        Assert.Equal("corr-3a1-001", notification.CorrelationId);
    }

    private static ApplicationAssessmentService CreateService(
        ITniApplicationRepository appRepo,
        ICurrentEmployeeService current,
        CapturingPublisher publisher,
        ITniApplicationAssessmentRepository? assessmentRepo = null)
    {
        return new ApplicationAssessmentService(
            appRepo,
            Proxy<ITniApplicationDocumentRepository>((m, _) => m.Name == "GetByApplicationIdAsync" ? Array.Empty<TniApplicationDocument>() : null),
            Proxy<ITniDocumentExtractionRepository>((_, _) => null),
            Proxy<ITniNormalizedDocumentExtractionRepository>((_, _) => null),
            assessmentRepo ?? Proxy<ITniApplicationAssessmentRepository>((_, _) => null),
            current,
            new StubPolicyEvaluator(),
            publisher);
    }

    private static TniApplication CreateApplication(Guid userId, string employeeId) => TniApplication.Create(
        userId, employeeId, "TNI-TEST-001", "AZ-204", "Microsoft", "AZ-204", "Certification",
        new DateTime(2026, 12, 1), "Passed", 20000m, "SP-001", new DateTime(2026, 1, 1), null,
        20000m, 0m, 0m, 20000m, null);

    private static T Proxy<T>(Func<MethodInfo, object?[]?, object?> handler) where T : class
    {
        var proxy = DispatchProxy.Create<T, RepositoryProxy>();
        ((RepositoryProxy)(object)proxy).Handler = handler;
        return proxy;
    }

    public class RepositoryProxy : DispatchProxy
    {
        public Func<MethodInfo, object?[]?, object?> Handler { get; set; } = (_, _) => null;
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var value = Handler(targetMethod!, args);
            var returnType = targetMethod!.ReturnType;
            if (returnType == typeof(Task)) return Task.CompletedTask;
            if (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>))
                return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(returnType.GenericTypeArguments[0]).Invoke(null, new[] { value });
            return value;
        }
    }

    private sealed class StubCurrentEmployeeService(CurrentEmployee? employee, bool throwIfCalled = false) : ICurrentEmployeeService
    {
        public int Calls { get; private set; }
        public Task<CurrentEmployee> GetCurrentEmployeeAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            if (throwIfCalled) throw new InvalidOperationException("Current employee context must not be accessed by system assessment.");
            return Task.FromResult(employee!);
        }
    }

    private sealed class StubPolicyEvaluator : IPolicyEvaluator
    {
        public PolicyEvaluationResult Evaluate(PolicyEvaluationRequest request) => new();
        public Task<PolicyEvaluationResult> EvaluateAsync(PolicyEvaluationRequest request, CancellationToken cancellationToken = default) => Task.FromResult(new PolicyEvaluationResult());
    }

    private sealed class CapturingPublisher : IPublisher
    {
        public List<INotification> Notifications { get; } = [];
        public Task Publish(object notification, CancellationToken cancellationToken = default)
        {
            if (notification is INotification typed) Notifications.Add(typed);
            return Task.CompletedTask;
        }
        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification
        {
            Notifications.Add(notification);
            return Task.CompletedTask;
        }
    }
}
