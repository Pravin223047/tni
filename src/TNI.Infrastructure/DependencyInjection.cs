using Azure.AI.DocumentIntelligence;
using Azure.Core;
using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TNI.Application.Abstractions.Authentication;
using TNI.Application.Abstractions.Documents;
using TNI.Application.Abstractions.Email;
using MediatR;
using TNI.Application.Abstractions.Identity;
using TNI.Application.Abstractions.Persistence;
using TNI.Application.Abstractions.Reports;
using TNI.Application.Abstractions.Signatures;
using TNI.Application.Abstractions.Storage;
using TNI.Application.Abstractions.Verification;
using TNI.Application.Features.DocumentIntelligence.Services;
using TNI.Application.Features.Training;
using TNI.Infrastructure.Configuration;
using TNI.Infrastructure.Identity;
using TNI.Infrastructure.Persistence;
using TNI.Infrastructure.Persistence.Context;
using TNI.Infrastructure.Persistence.Repositories;
using TNI.Infrastructure.Reports;
using TNI.Infrastructure.Services.Authentication;
using TNI.Infrastructure.Services.Documents;
using TNI.Infrastructure.Services.Email;
using TNI.Infrastructure.Services.Verification;
using TNI.Infrastructure.Services.Processing;
using TNI.Infrastructure.Services.Signatures;
using TNI.Application.Abstractions.Processing;
using TNI.Infrastructure.Services.Submissions;
using TNI.Infrastructure.Storage;
using TNI.Infrastructure.Validators;
using TNI.Application.Abstractions.Policy;
using TNI.Application.Features.Policy.Services;
using QuestPDF.Infrastructure;

namespace TNI.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddDbContext<TNIIntelligenceDbContext>(options =>
            options.UseSqlServer(
                configuration.GetConnectionString("TNIConnection")));
        services.AddHostedService<IdentityRoleProvisioningService>();
        services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(
            options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.User.RequireUniqueEmail = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan =
                    TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<TNIIntelligenceDbContext>()
            .AddDefaultTokenProviders();
        services.Configure<DataProtectionTokenProviderOptions>(options =>
        {
            options.TokenLifespan = TimeSpan.FromMinutes(15);
        });
        services.Configure<IdentityOptions>(options =>
        {
            options.SignIn.RequireConfirmedEmail = true;
        });
        services.AddScoped<ICompanyEmailValidator, CompanyEmailValidator>();
        services.AddScoped<IEmployeeIdentityService, EmployeeIdentityService>();
        services.AddScoped<IEmailTemplateRenderer, EmailTemplateRenderer>();
        services.AddScoped<IEmailSender, MailKitEmailSender>();
        services.AddScoped<ISponsorshipAcknowledgementMailbox, MailKitSponsorshipAcknowledgementMailbox>();
        services.AddScoped<IApprovalSignatureProvider, ApprovalSignatureProvider>();
        services.AddScoped<IReportEmailSender, MailKitReportEmailSender>();
        services.AddScoped<IFinalDecisionEmailSender, MailKitFinalDecisionEmailSender>();
        services.Configure<TniFinalDecisionDispatchOptions>(configuration.GetSection(TniFinalDecisionDispatchOptions.SectionName));
        services.AddHostedService<TniFinalDecisionWorker>();
        services.AddScoped<IReportEmailRecipientProvider, ReportEmailRecipientProvider>();
        services.AddScoped<IReportEmailDeliveryService, ReportEmailDeliveryService>();
        services.AddScoped<ITniReportEmailDeliveryRepository, TniReportEmailDeliveryRepository>();
        services.AddScoped<ITniReportDispatchJobRepository, TniReportDispatchJobRepository>();
        services.AddScoped<ITniApplicationProcessingJobRepository, TniApplicationProcessingJobRepository>();
        services.AddScoped<IApplicationProcessingEnqueuer, ApplicationProcessingEnqueuer>();
        services.AddScoped<ITniApplicationWorkflowEventWriter, TniApplicationWorkflowEventWriter>();
        services.AddScoped<TNI.Application.Abstractions.Reports.IReportDispatchQueue, ReportDispatchQueue>();
        services.AddScoped<INotificationHandler<TNI.Application.Features.Assessment.Events.AssessmentCompletedNotification>, AssessmentCompletedReportDispatchHandler>();
        services.Configure<ReportDispatchOptions>(configuration.GetSection(ReportDispatchOptions.SectionName));
        services.AddScoped<IEmployeeLoginService, EmployeeLoginService>();
        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddScoped<
            ITniApplicationRepository,
            TniApplicationRepository>();
        services.AddScoped<
            ITniDocumentExtractionRepository,
            TniDocumentExtractionRepository>();
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<
            ITniApplicationDocumentRepository,
            TniApplicationDocumentRepository>();
        services.AddScoped<
            ITniNormalizedDocumentExtractionRepository,
            TniNormalizedDocumentExtractionRepository>();
        services.AddHttpContextAccessor();
        services.AddScoped<
            ICurrentEmployeeService,
            CurrentEmployeeService>();
        var useLocalStorage =
            environment.IsDevelopment() &&
            configuration.GetValue<bool>(
                "AzureBlobStorage:UseLocalFileStorage");
        TokenCredential azureCredential = environment.IsDevelopment()
            ? new AzureCliCredential()
            : new ManagedIdentityCredential(
                ManagedIdentityId.SystemAssigned);
        services.AddSingleton<TokenCredential>(azureCredential);
        var storageConnectionString =
            configuration["AzureBlobStorage:ConnectionString"];
        if (string.IsNullOrWhiteSpace(storageConnectionString))
        {
            var storageAccountName =
                configuration["AzureBlobStorage:AccountName"];
            if (string.IsNullOrWhiteSpace(storageAccountName))
            {
                throw new InvalidOperationException(
                    "Azure Blob Storage account name or connection string is not configured.");
            }
            var blobServiceUri = new Uri(
                $"https://{storageAccountName}.blob.core.windows.net");
            services.AddSingleton(provider =>
            {
                var credential =
                    provider.GetRequiredService<TokenCredential>();
                return new BlobServiceClient(
                    blobServiceUri,
                    credential);
            });
        }
        else
        {
            services.AddSingleton(_ =>
                new BlobServiceClient(storageConnectionString));
        }
        if (useLocalStorage)
        {
            services.AddScoped<LocalDocumentStorageService>();
            services.AddScoped<AzureBlobDocumentStorageService>();
            services.AddScoped<
                IDocumentStorageService,
                DevelopmentDocumentStorageService>();
        }
        else
        {
            services.AddScoped<
                IDocumentStorageService,
                AzureBlobDocumentStorageService>();
        }
        services.Configure<DocumentIntelligenceOptions>(
            configuration.GetSection(
                DocumentIntelligenceOptions.SectionName));
        services.AddSingleton(provider =>
        {
            var options = provider
                .GetRequiredService<
                    Microsoft.Extensions.Options.IOptions<DocumentIntelligenceOptions>>()
                .Value;
            var credential =
                provider.GetRequiredService<TokenCredential>();
            return new DocumentIntelligenceClient(
                new Uri(options.Endpoint),
                credential);
        });
        services.AddScoped<
            IDocumentContentValidator,
            DocumentContentValidator>();
        services.AddScoped<
            IDocumentVerificationService,
            DocumentVerificationService>();
        services.AddScoped<
            IDocumentContentExtractor,
            AzureDocumentIntelligenceService>();
        services.AddScoped<
            IDocumentDataNormalizer,
            DocumentDataNormalizer>();
        services.AddScoped<
            ITniSemanticDocumentExtractionRepository,
            TniSemanticDocumentExtractionRepository>();
        services.AddOptions<StructuredDocumentModelOptions>()
            .Bind(configuration.GetSection(
                StructuredDocumentModelOptions.SectionName))
            .Validate(
                options =>
                    !options.Enabled ||
                    (
                        options.Provider == "AzureAIFoundry" &&
                        Uri.TryCreate(
                            options.Endpoint,
                            UriKind.Absolute,
                            out var endpoint) &&
                        endpoint.Scheme == Uri.UriSchemeHttps &&
                        !string.IsNullOrWhiteSpace(options.DeploymentName)
                    ),
                "When enabled, configure AzureAIFoundry, a valid HTTPS endpoint and deployment name.")
            .ValidateOnStart();
        services.AddScoped<
            IDocumentSemanticSchemaProvider,
            DocumentSemanticSchemaProvider>();
        services.AddHttpClient<
            IStructuredDocumentModel,
            AzureFoundryStructuredDocumentModel>();
        services.AddScoped<
            IDocumentSemanticExtractor,
            DocumentSemanticExtractor>();
        services.AddScoped<
            ITniApplicationAssessmentRepository,
            TniApplicationAssessmentRepository>();
        services.AddScoped<
            ITniApplicationReportRepository,
            TniApplicationReportRepository>();
        services.AddScoped<
            ITniReportGenerationRepository,
            TniReportGenerationRepository>();
        services.AddScoped<
            IApplicationReportDataProvider,
            ApplicationReportDataProvider>();
        services.Configure<TniReportBrandingOptions>(
            configuration.GetSection(
                TniReportBrandingOptions.SectionName));
        services.AddScoped<
            IApplicationReportGenerator,
            ApplicationReportPdfGenerator>();
        services.AddScoped<IFinalDecisionPdfGenerator, FinalDecisionPdfGenerator>();
        services.AddScoped<ISponsorshipLetterPdfGenerator, SponsorshipLetterPdfGenerator>();
        services.AddScoped<
            IApplicationReportOrchestrator,
            ApplicationReportOrchestrator>();

        QuestPDF.Settings.License = LicenseType.Community;

        services.AddScoped<IApplicationProcessingJobProcessor, ApplicationProcessingJobProcessor>();
        services.AddHostedService<TniApplicationProcessingWorker>();
        services.AddHostedService<ApplicationProcessingBackfillWorker>();
        services.AddHostedService<DocumentVerificationRetryWorker>();
        services.AddHostedService<IncompleteSubmissionMonitorWorker>();
        services.AddHostedService<ReportDispatchWorker>();
        return services;
    }
}
