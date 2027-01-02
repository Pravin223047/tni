using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;

using TNI.Application.Common.Behaviors;
using TNI.Application.Abstractions.Policy;
using TNI.Application.Features.Assessment.Services;
using TNI.Application.Features.DocumentIntelligence;
using TNI.Application.Features.DocumentIntelligence.Commands.AnalyzeApplicationDocument;
using TNI.Application.Features.DocumentVerification;
using TNI.Application.Features.DocumentVerification.Commands.VerifyApplicationDocument;
using TNI.Application.Features.Policy.Services;
using TNI.Application.Features.Training;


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
        services.AddScoped<ITrainingApplicationAnalysisService, TrainingApplicationAnalysisService>();
        services.AddScoped<ISponsorshipAcknowledgementClassifier, SponsorshipAcknowledgementClassifier>();
        services.AddScoped<ApplicationAssessmentService>();
        services.AddScoped<IApplicationAssessmentService>(sp => sp.GetRequiredService<ApplicationAssessmentService>());
        services.AddScoped<ISystemApplicationAssessmentService>(sp => sp.GetRequiredService<ApplicationAssessmentService>());

        // Share the exact MediatR handler instances with trusted internal worker contracts.
        services.AddScoped<AnalyzeApplicationDocumentCommandHandler>();
        services.AddScoped<IRequestHandler<AnalyzeApplicationDocumentCommand, AnalyzeApplicationDocumentResult?>>(sp =>
            sp.GetRequiredService<AnalyzeApplicationDocumentCommandHandler>());
        services.AddScoped<ISystemDocumentAnalysisService>(sp =>
            sp.GetRequiredService<AnalyzeApplicationDocumentCommandHandler>());

        services.AddScoped<VerifyApplicationDocumentCommandHandler>();
        services.AddScoped<IRequestHandler<VerifyApplicationDocumentCommand, TNI.Application.Abstractions.Verification.DocumentVerificationResult?>>(sp =>
            sp.GetRequiredService<VerifyApplicationDocumentCommandHandler>());
        services.AddScoped<ISystemDocumentVerificationService>(sp =>
            sp.GetRequiredService<VerifyApplicationDocumentCommandHandler>());

        return services;

    }

}
