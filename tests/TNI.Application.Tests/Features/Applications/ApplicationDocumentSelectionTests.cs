using TNI.Application.Features.Applications.Queries.Shared;
using TNI.Domain.Entities;
using TNI.Domain.Enums;

namespace TNI.Application.Tests.Features.Applications;

public sealed class ApplicationDocumentSelectionTests
{
    [Fact]
    public void SelectVisible_ReturnsAllFourRequiredTypes_AndPrefersCurrentVersion()
    {
        var applicationId = Guid.NewGuid();
        var employeeId = Guid.NewGuid();
        var types = new[]
        {
            TniDocumentType.SponsorshipApprovalLetter,
            TniDocumentType.BankStatement,
            TniDocumentType.ExamPaymentReceipt,
            TniDocumentType.ExamCertificate
        };
        var documents = types.Select((type, index) => TniApplicationDocument.Create(
            applicationId, employeeId, type, $"document-{index + 1}.pdf",
            $"applications/{applicationId:N}/{index + 1}.pdf", new string('A', 64),
            "application/pdf", 1024)).ToList();

        var selected = ApplicationDocumentSelection.SelectVisible(documents);

        Assert.Equal(4, selected.Count);
        Assert.Equal(types, selected.Select(x => x.DocumentType));
        Assert.All(selected, document => Assert.True(document.IsCurrent));
    }
}
