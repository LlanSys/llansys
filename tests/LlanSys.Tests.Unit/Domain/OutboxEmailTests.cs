using LlanSys.Web.Domain.Features.Notifications;

namespace LlanSys.Tests.Unit.Domain;

public sealed class OutboxEmailTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void FailuresBackOffThenGiveUp()
    {
        var email = Queue();

        for (var i = 0; i < OutboxEmail.RetryDelays.Length; i++)
        {
            email.MarkAttemptFailed("Smtp", "down", Now);
            Assert.Equal(OutboxEmailStatus.Pending, email.Status);
            Assert.Equal(Now + OutboxEmail.RetryDelays[i], email.NextAttemptAt);
        }

        email.MarkAttemptFailed("Smtp", "still down", Now);

        Assert.Equal(OutboxEmailStatus.Failed, email.Status);
        Assert.Equal(OutboxEmail.RetryDelays.Length + 1, email.Attempts);
        Assert.Equal("still down", email.LastError);
    }

    [Fact]
    public void StaffRetryRestartsAFailedEmail()
    {
        var email = Queue();
        for (var i = 0; i <= OutboxEmail.RetryDelays.Length; i++)
        {
            email.MarkAttemptFailed("Smtp", "down", Now);
        }

        Assert.True(email.Requeue(Now.AddDays(1)));

        Assert.Equal(OutboxEmailStatus.Pending, email.Status);
        Assert.Equal(0, email.Attempts);
        Assert.Equal(Now.AddDays(1), email.NextAttemptAt);
    }

    [Fact]
    public void OnlyFailedEmailsCanBeRetried()
    {
        Assert.False(Queue().Requeue(Now));
    }

    [Fact]
    public void LongErrorsAreTruncated()
    {
        var email = Queue();
        email.MarkAttemptFailed("Smtp", new string('x', 5000), Now);

        Assert.Equal(1000, email.LastError!.Length);
    }

    private static OutboxEmail Queue()
    {
        return OutboxEmail.Queue("test", "a@example.test", null, "Subject", "<p>Hi</p>", "Hi", null, Now);
    }
}
