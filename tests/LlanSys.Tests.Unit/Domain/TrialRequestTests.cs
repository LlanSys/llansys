using LlanSys.Web.Domain.Features.Trials;

namespace LlanSys.Tests.Unit.Domain;

public sealed class TrialRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void SubmitNormalisesContactDetails()
    {
        var request = Submit();

        Assert.Equal(TrialStatus.Requested, request.Status);
        Assert.Equal("jane@example.test", request.ContactEmail);
        Assert.Equal("Test College", request.CompanyName);
        Assert.Null(request.ContactPhone);
        Assert.Null(request.Notes);
    }

    [Theory]
    [InlineData(TrialStatus.Requested, TrialStatus.Qualified, true)]
    [InlineData(TrialStatus.Requested, TrialStatus.Rejected, true)]
    [InlineData(TrialStatus.Requested, TrialStatus.Active, false)]
    [InlineData(TrialStatus.Qualified, TrialStatus.Provisioned, true)]
    [InlineData(TrialStatus.Provisioned, TrialStatus.Active, true)]
    [InlineData(TrialStatus.Active, TrialStatus.Converted, true)]
    [InlineData(TrialStatus.Converted, TrialStatus.Qualified, false)]
    [InlineData(TrialStatus.Rejected, TrialStatus.Qualified, true)]
    public void PipelineAllowsOnlyDefinedMoves(TrialStatus from, TrialStatus to, bool allowed)
    {
        Assert.Equal(allowed, TrialPipeline.CanMove(from, to));
    }

    [Fact]
    public void TransitionRecordsActorAndTime()
    {
        var request = Submit();

        Assert.True(request.TransitionTo(TrialStatus.Qualified, "sales@llansys.test", Now.AddHours(1)));

        Assert.Equal(TrialStatus.Qualified, request.Status);
        Assert.Equal("sales@llansys.test", request.StatusChangedBy);
        Assert.Equal(Now.AddHours(1), request.StatusChangedAt);
    }

    [Fact]
    public void InvalidTransitionChangesNothing()
    {
        var request = Submit();

        Assert.False(request.TransitionTo(TrialStatus.Converted, "sales@llansys.test", Now));

        Assert.Equal(TrialStatus.Requested, request.Status);
        Assert.Null(request.StatusChangedBy);
    }

    private static TrialRequest Submit()
    {
        return TrialRequest.Submit(
            Guid.NewGuid(),
            "  Test College ",
            "Jane",
            " Jane@Example.TEST ",
            "  ",
            OrganisationSize.Small,
            TrialSource.Trial,
            " ",
            Now);
    }
}
