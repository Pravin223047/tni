using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TNI.API.Controllers;
using TNI.Domain.Policies;

namespace TNI.API.Tests;

public sealed class HrClaimsControllerContractTests
{
    [Fact]
    public void Controller_RequiresHrReviewerOrExactAdminPolicy()
    {
        var attribute = typeof(HrClaimsController).GetCustomAttribute<AuthorizeAttribute>();
        Assert.NotNull(attribute);
        Assert.Equal(TniAdminPolicy.HrAccessPolicy, attribute!.Policy);
        Assert.Null(attribute.Roles);
    }

    [Theory]
    [InlineData("Queue")]
    [InlineData("Details")]
    [InlineData("Timeline")]
    [InlineData("Approve")]
    [InlineData("Reject")]
    [InlineData("RequestInformation")]
    [InlineData("Download")]
    [InlineData("DownloadReport")]
    [InlineData("VerifyDocument")]
    [InlineData("AnalyzeDocument")]
    [InlineData("ResolveManualDocumentReview")]
    public void HrEndpoints_ArePresent(string method)
    {
        Assert.Contains(typeof(HrClaimsController).GetMethods(BindingFlags.Public | BindingFlags.Instance),
            x => x.Name == method);
    }
    [Fact]
    public void HrQueueItem_ExposesExamCodeForReviewerSearchContext()
    {
        var property = typeof(HrClaimsController.QueueItem).GetProperty("ExamCode");

        Assert.NotNull(property);
        Assert.Equal(typeof(string), property!.PropertyType);
    }

}
