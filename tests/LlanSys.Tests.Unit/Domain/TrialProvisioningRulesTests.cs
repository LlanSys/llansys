using LlanSys.Web.Domain.Features.Trials;

namespace LlanSys.Tests.Unit.Domain;

public sealed class TrialProvisioningRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 22, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("https://school.llaned.example/welcome", true)]
    [InlineData("http://localhost:5100/welcome", true)]
    [InlineData("http://school.llaned.example", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("/relative", false)]
    [InlineData(null, false)]
    public void OnlySafeSignInLinksAreAccepted(string? url, bool expected)
    {
        Assert.Equal(expected, TrialRequest.IsSafeUrl(url));
    }

    [Fact]
    public void OnlyQualifiedFreeTrialsCanBeProvisioned()
    {
        var trial = Submit(TrialSource.Trial);
        Assert.False(trial.MarkProvisioned("https://t.example", null, Now.AddDays(14), "staff", Now));

        trial.TransitionTo(TrialStatus.Qualified, "staff", Now);
        Assert.True(trial.MarkProvisioned("https://t.example", "acc-1", Now.AddDays(14), "staff", Now));
        Assert.Equal(TrialStatus.Provisioned, trial.Status);

        var sales = Submit(TrialSource.Sales);
        sales.TransitionTo(TrialStatus.Qualified, "staff", Now);
        Assert.False(sales.MarkProvisioned("https://t.example", null, Now.AddDays(14), "staff", Now));
    }

    [Fact]
    public void ReminderIsDueOnceInsideTheWindowAndTrialExpiresAtItsEnd()
    {
        var trial = Submit(TrialSource.Trial);
        trial.TransitionTo(TrialStatus.Qualified, "staff", Now);
        trial.MarkProvisioned("https://t.example", null, Now.AddDays(10), "staff", Now);

        Assert.False(trial.NeedsReminder(Now.AddDays(5), TimeSpan.FromDays(3)));
        Assert.True(trial.NeedsReminder(Now.AddDays(8), TimeSpan.FromDays(3)));
        trial.MarkReminderSent(Now.AddDays(8));
        Assert.False(trial.NeedsReminder(Now.AddDays(9), TimeSpan.FromDays(3)));

        Assert.False(trial.ExpireIfDue(Now.AddDays(9)));
        Assert.True(trial.ExpireIfDue(Now.AddDays(10)));
        Assert.Equal(TrialStatus.Expired, trial.Status);
        Assert.Equal("system", trial.StatusChangedBy);
    }

    private static TrialRequest Submit(TrialSource source)
    {
        return TrialRequest.Submit(Guid.NewGuid(), "Acme", "Jane", "jane@acme.test", null, OrganisationSize.Small, source, null, Now);
    }
}
