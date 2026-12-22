using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;

using TNI.Application.Common.Behaviors;
using TNI.Application.Abstractions.Policy;
using TNI.Application.Features.Assessment.Services;
using TNI.Application.Features.Policy.Services;


namespace TNI.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(
        this IServiceCollection services)
    {
        var assembly = Assembly.GetExecutingAssembly();
        services.AddMediatR(configuration =>
        {
            configuration.RegisterServicesFromAssembly(assembly);
            configuration.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });

        services.AddValidatorsFromAssembly(assembly);

        services.AddScoped<IPolicyEvaluator, PolicyEvaluator>();
        services.AddScoped<ApplicationAssessmentService>();
        services.AddScoped<IApplicationAssessmentService>(sp => sp.GetRequiredService<ApplicationAssessmentService>());
        services.AddScoped<ISystemApplicationAssessmentService>(sp => sp.GetRequiredService<ApplicationAssessmentService>());

        return services;

    }

}
