using TNI.Application.Abstractions.Documents;

using TNI.Application.Features.DocumentIntelligence.Services;

using TNI.Domain.Enums;

using Xunit;

namespace TNI.Infrastructure.Tests.DocumentIntelligence;

public sealed class DocumentSemanticSchemaProviderTests

{

    private readonly IDocumentSemanticSchemaProvider _provider =

        new DocumentSemanticSchemaProvider();

    [Theory]

    [InlineData(TniDocumentType.ScholarshipApprovalLetter)]

    [InlineData(TniDocumentType.BankStatement)]

    [InlineData(TniDocumentType.ExamPaymentReceipt)]

    [InlineData(TniDocumentType.ExamCertificate)]

    public void GetSchema_ShouldReturnSchema_ForSupportedDocumentTypes(

        TniDocumentType documentType)

    {

        // Act

        var schema = _provider.GetSchema(documentType);

        // Assert

        Assert.NotNull(schema);

        Assert.Equal(documentType.ToString(), schema.DocumentType);

        Assert.False(string.IsNullOrWhiteSpace(schema.Description));

        Assert.False(string.IsNullOrWhiteSpace(schema.ExtractionInstructions));

        Assert.NotEmpty(schema.Fields);

    }

    [Theory]

    [InlineData(TniDocumentType.ScholarshipApprovalLetter)]

    [InlineData(TniDocumentType.BankStatement)]

    [InlineData(TniDocumentType.ExamPaymentReceipt)]

    [InlineData(TniDocumentType.ExamCertificate)]

    public void GetSchema_ShouldNotContainDuplicateFieldNames(

        TniDocumentType documentType)

    {

        // Act

        var schema = _provider.GetSchema(documentType);

        // Assert

        var fieldNames = schema.Fields

            .Select(field => field.Name)

            .ToList();

        Assert.Equal(

            fieldNames.Count,

            fieldNames.Distinct(StringComparer.OrdinalIgnoreCase).Count());

    }

    [Fact]

    public void ScholarshipApprovalLetter_ShouldDefineExpectedFields()

    {

        // Act

        var schema = _provider.GetSchema(

            TniDocumentType.ScholarshipApprovalLetter);

        // Assert

        Assert.Contains(schema.Fields, field =>

            field.Name == "EmployeeId" && field.IsRequired);

        Assert.Contains(schema.Fields, field =>

            field.Name == "EmployeeName" && field.IsRequired);

        Assert.Contains(schema.Fields, field =>

            field.Name == "CertificationName" && field.IsRequired);

        Assert.Contains(schema.Fields, field =>

            field.Name == "ApprovedAmount" &&

            field.DataType == "decimal");

    }

    [Fact]

    public void BankStatement_ShouldSupportRepeatableTransactionFields()

    {

        // Act

        var schema = _provider.GetSchema(

            TniDocumentType.BankStatement);

        // Assert

        Assert.Contains(schema.Fields, field =>

            field.Name == "TransactionDate" &&

            field.IsRepeatable);

        Assert.Contains(schema.Fields, field =>

            field.Name == "TransactionAmount" &&

            field.IsRepeatable);

        Assert.Contains(schema.Fields, field =>

            field.Name == "TransactionReference" &&

            field.IsRepeatable);

    }

    [Fact]

    public void ExamPaymentReceipt_ShouldDefinePaymentFields()

    {

        // Act

        var schema = _provider.GetSchema(

            TniDocumentType.ExamPaymentReceipt);

        // Assert

        Assert.Contains(schema.Fields, field =>

            field.Name == "CandidateName" &&

            field.IsRequired);

        Assert.Contains(schema.Fields, field =>

            field.Name == "TransactionDate" &&

            field.IsRequired);

        Assert.Contains(schema.Fields, field =>

            field.Name == "TransactionAmount" &&

            field.IsRequired &&

            field.DataType == "decimal");

    }

    [Fact]

    public void ExamCertificate_ShouldDefineCertificationFields()

    {

        // Act

        var schema = _provider.GetSchema(

            TniDocumentType.ExamCertificate);

        // Assert

        Assert.Contains(schema.Fields, field =>

            field.Name == "CandidateName" &&

            field.IsRequired);

        Assert.Contains(schema.Fields, field =>

            field.Name == "CertificationName" &&

            field.IsRequired);

        Assert.Contains(schema.Fields, field =>

            field.Name == "IssueDate" &&

            field.IsRequired &&

            field.DataType == "date");

    }

    [Fact]

    public void GetSchema_ShouldThrow_ForUnsupportedDocumentType()

    {

        // Arrange

        var unsupportedDocumentType = (TniDocumentType)999;

        // Act

        var exception = Assert.Throws<NotSupportedException>(

            () => _provider.GetSchema(unsupportedDocumentType));

        // Assert

        Assert.Contains(

            "No semantic extraction schema",

            exception.Message);

    }

}
