using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MediatR;
using TNI.Application.Abstractions.Persistence;
using TNI.Domain.Entities;
using TNI.Domain.Enums;
using TNI.Application.Abstractions.Identity;

namespace TNI.Application.Features.CreateApplication.Commands;

public sealed class CreateApplicationCommandHandler
    : IRequestHandler<CreateApplicationCommand, Guid>
{
    private readonly ITniApplicationRepository _repository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICurrentEmployeeService _currentEmployeeService;
    public CreateApplicationCommandHandler(
        ITniApplicationRepository repository,
        IUnitOfWork unitOfWork,
        ICurrentEmployeeService currentEmployeeService)
    {
        _repository = repository;
        _unitOfWork = unitOfWork;
        _currentEmployeeService = currentEmployeeService;
    }

    public async Task<Guid> Handle(
        CreateApplicationCommand request,
        CancellationToken cancellationToken)
    {
        var employee = await _currentEmployeeService.GetCurrentEmployeeAsync(
            cancellationToken);
        var fingerprint = CreateFingerprint(request);
        if (request.IdempotencyKey is Guid existingKey)
        {
            if (existingKey == Guid.Empty)
                throw new ArgumentException("A valid idempotency key is required.", nameof(request));
            var existing = await _repository.GetByEmployeeAndIdempotencyKeyAsync(employee.UserId, existingKey, cancellationToken);
            if (existing is not null)
            {
                if (!string.Equals(existing.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                    throw new IdempotencyKeyConflictException();
                return existing.Id;
            }
        }

        // A TNI-issued sponsorship can be claimed only while Active:
        // acknowledgement activates it and it cancels after 60 days.
        // External sponsorship references are unaffected.
        if (!string.IsNullOrWhiteSpace(request.ApprovalReference))
        {
            var sponsorshipStatus = await _repository.GetTrainingSponsorshipStatusAsync(
                employee.UserId, request.ApprovalReference, cancellationToken);
            if (sponsorshipStatus == TrainingApplicationStatus.Approved)
                throw new InvalidOperationException(
                    "Acknowledge the sponsorship letter by email before starting the claim. The sponsorship becomes Active only after your acknowledgement reply is detected.");
            if (sponsorshipStatus == TrainingApplicationStatus.SponsorshipCancelled)
                throw new InvalidOperationException(
                    "The sponsorship letter was Active only for 60 days from the date of issue and is cancelled. A claim cannot be created against it.");
        }
        var priorClaims = await _repository.GetByEmployeeUserIdAsync(employee.UserId, cancellationToken);
        var closedDuplicate = priorClaims.FirstOrDefault(x =>
            x.Status != TniApplicationStatus.Draft &&
            (string.Equals(x.ApprovalReference?.Trim(), request.ApprovalReference?.Trim(), StringComparison.OrdinalIgnoreCase) ||
             (string.Equals(x.ExamCode?.Trim(), request.ExamCode?.Trim(), StringComparison.OrdinalIgnoreCase) &&
              string.Equals(x.CertificationName?.Trim(), request.CertificationName?.Trim(), StringComparison.OrdinalIgnoreCase))));
        if (closedDuplicate is not null)
            throw new InvalidOperationException(closedDuplicate.Status is TniApplicationStatus.Approved or TniApplicationStatus.Rejected
                ? $"This claim is already closed ({closedDuplicate.Status} — Closed) as {closedDuplicate.ApplicationNumber}. A duplicate claim for the same sponsorship reference/exam cannot be created."
                : $"A claim for the same sponsorship reference/exam already exists as {closedDuplicate.ApplicationNumber}. Please continue that claim instead of creating a duplicate.");
        var applicationNumber = $"TNI-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}"
            .ToUpperInvariant();
        var application = TniApplication.Create(
            employee.UserId,
            employee.EmployeeId,
            applicationNumber,
            request.CertificationName,
            request.Provider,
            request.ExamCode,
            request.Category,
            request.ExamDate.ToDateTime(TimeOnly.MinValue),
            request.Result,
            request.ApprovedAmount,
            request.ApprovalReference,
            request.ApprovalDate.ToDateTime(TimeOnly.MinValue),
            request.SponsorshipNotes,
            request.OriginalExamFee,
            request.DiscountAmount,
            request.TaxAmount,
            request.ActualAmountPaid,
            request.PaymentNotes,
            request.IdempotencyKey,
            request.IdempotencyKey.HasValue ? fingerprint : null);
        if (request.IdempotencyKey.HasValue)
        {
            // Infrastructure handles the unique-index race; the Application layer owns the business conflict.
            var persisted = await _repository.AddOrGetByIdempotencyAsync(application, cancellationToken);
            if (persisted is null || !string.Equals(persisted.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                throw new IdempotencyKeyConflictException();
            return persisted.Id;
        }

        await _repository.AddAsync(application, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return application.Id;
    }

    private static string CreateFingerprint(CreateApplicationCommand request)
    {
        var canonical = JsonSerializer.Serialize(new
        {
            request.CertificationName, request.Provider, request.ExamCode, request.Category,
            request.ExamDate, request.Result, request.ApprovedAmount, request.ApprovalReference,
            request.ApprovalDate, request.SponsorshipNotes, request.OriginalExamFee,
            request.DiscountAmount, request.TaxAmount, request.ActualAmountPaid, request.PaymentNotes
        });
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}
 