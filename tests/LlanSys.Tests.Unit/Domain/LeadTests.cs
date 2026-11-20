using LlanSys.Web.Domain.Features.Leads;

namespace LlanSys.Tests.Unit.Domain;

public sealed class LeadTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ReceiveNormalisesInputAndLogsReceipt()
    {
        var lead = Receive();

        Assert.Equal(LeadStatus.New, lead.Status);
        Assert.Equal("jane@example.test", lead.Email);
        Assert.Null(lead.Phone);
        Assert.Equal(["Priority"], lead.Details.Keys);
        Assert.Equal("Received", Assert.Single(lead.Activities).Action);
    }

    [Fact]
    public void AssigningANewLeadMovesItToAssigned()
    {
        var lead = Receive();

        lead.AssignTo("sales@llansys.test", "admin@llansys.test", Now);

        Assert.Equal(LeadStatus.Assigned, lead.Status);
        Assert.Equal("sales@llansys.test", lead.AssignedTo);
        Assert.Equal("admin@llansys.test", lead.Activities[^1].Actor);
    }

    [Fact]
    public void ClosingRequiresAnOutcome()
    {
        var lead = Receive();

        Assert.False(lead.MoveTo(LeadStatus.Closed, null, "staff", null, Now));
        Assert.True(lead.MoveTo(LeadStatus.Closed, LeadOutcome.Won, "staff", "Signed up", Now));
        Assert.Equal(LeadOutcome.Won, lead.Outcome);
        Assert.Equal("Signed up", lead.Activities[^1].Note);
    }

    [Fact]
    public void OutcomeIsOnlyForClosing()
    {
        Assert.False(Receive().MoveTo(LeadStatus.InProgress, LeadOutcome.Won, "staff", null, Now));
    }

    [Theory]
    [InlineData(LeadStatus.New, LeadStatus.WaitingForCustomer, false)]
    [InlineData(LeadStatus.Assigned, LeadStatus.WaitingForCustomer, true)]
    [InlineData(LeadStatus.WaitingForCustomer, LeadStatus.InProgress, true)]
    [InlineData(LeadStatus.Closed, LeadStatus.InProgress, true)]
    [InlineData(LeadStatus.Closed, LeadStatus.New, false)]
    public void PipelineAllowsOnlyDefinedMoves(LeadStatus from, LeadStatus to, bool allowed)
    {
        Assert.Equal(allowed, LeadPipeline.CanMove(from, to));
    }

    private static Lead Receive()
    {
        return Lead.Receive(
            LeadType.Support,
            "LS-2611-ABCDE",
            " Jane ",
            " Jane@Example.TEST ",
            " ",
            null,
            "llanpos",
            "Till freezes",
            "Details",
            new Dictionary<string, string> { ["Priority"] = "High", ["Empty"] = " " },
            marketingConsent: false,
            sourceIpHash: null,
            Now);
    }
}
