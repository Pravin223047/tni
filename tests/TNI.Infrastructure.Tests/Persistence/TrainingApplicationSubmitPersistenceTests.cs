using Microsoft.EntityFrameworkCore;
using TNI.Domain.Entities;
using TNI.Domain.Enums;

namespace TNI.Infrastructure.Tests.Persistence;

public sealed class TrainingApplicationSubmitPersistenceTests
{
    private static void Apply(TrainingApplication application, string participantName) =>
        application.Update(
            "Yash", "Online", 30, "Trainee", "Pune-Magarpatta-DC-II", "Microsoft", "AZ-204", "Azure",
            "Build Azure skills", "Project needs Azure capability",
            "Supports delivery quality and reduces external dependency.",
            "Manager", 50000, 50000, "Cloud", "Beginner", "Intermediate",
            [TrainingParticipant.Create(participantName, "1102516", "AZ-204", "Beginner", 50000, true)]);

    [Fact]
    public async Task EditingSavedDraftAndSubmitting_ReplacesParticipantsAndPersistsAiAnalysis()
    {
        await using var fixture = new TestDatabaseFixture();
        var db = fixture.Context;

        var draft = TrainingApplication.Create(Guid.NewGuid(), "1102516", "TNI-TRN-TEST-SUBMIT");
        Apply(draft, "Original Participant");
        db.TrainingApplications.Add(draft);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        // Mirror the API update path: reload the tracked draft with its
        // participants, replace them with freshly created participant
        // entities, run AI analysis, submit, and save in one unit of work.
        var loaded = await db.TrainingApplications
            .Include(x => x.Participants)
            .Include(x => x.Events)
            .SingleAsync(x => x.Id == draft.Id);
        Apply(loaded, "Updated Participant");
        loaded.Submit("AI summary", "Approve", "No concerns");
        db.TrainingApplicationEvents.Add(TrainingApplicationEvent.Create(
            loaded.Id, "Submitted", "Draft", loaded.Status.ToString(),
            loaded.EmployeeUserId, "Employee", "AI analysis completed"));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var saved = await db.TrainingApplications
            .Include(x => x.Participants)
            .SingleAsync(x => x.Id == draft.Id);
        Assert.Equal(TrainingApplicationStatus.InReview, saved.Status);
        Assert.Equal("AI summary", saved.AiSummary);
        Assert.Equal("Approve", saved.AiRecommendation);
        var participant = Assert.Single(saved.Participants);
        Assert.Equal("Updated Participant", participant.Name);
        Assert.Equal(saved.Id, participant.TrainingApplicationId);
    }
}
