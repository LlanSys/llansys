using System.Net;
using LlanSys.Tests.Integration.Infrastructure;
using LlanSys.Web.Application.Features.Leads.Admin.WorkLead;
using LlanSys.Web.Application.Features.Leads.Public.SubmitLead;
using LlanSys.Web.Application.Features.Notifications.Common;
using LlanSys.Web.Domain.Features.Leads;
using LlanSys.Web.Domain.Features.Notifications;
using LlanSys.Web.Persistence.DataContext;
using LlanSys.Web.SharedKernel.Responses;
using LlanSys.Web.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LlanSys.Tests.Integration.Application;

/// <summary>Public forms, the email outbox and lead handling against a real PostgreSQL database.</summary>
[Collection(WebTestGroup.Name)]
public sealed class LeadAndOutboxTests(LlanSysWebFactory factory)
{
    [Fact]
    public async Task SubmissionSavesTheLeadWithStaffAlertAndAcknowledgement()
    {
        var email = Unique("support");

        var response = await SubmitAsync(Support(email));

        Assert.True(response.IsSuccess);
        Assert.Matches(@"^LS-\d{4}-[A-Z2-9]{5}$", response.Data!.Reference);

        var (lead, emails) = await LoadAsync(email);
        Assert.Equal(LeadType.Support, lead!.Type);
        Assert.Equal("High", lead.Details["Priority"]);
        Assert.Equal(2, emails.Count);
        Assert.Contains(emails, e => e.ToAddress == LlanSysWebFactory.StaffInbox && e.ReplyTo == email);
        Assert.Contains(emails, e => e.ToAddress == email && e.Subject.Contains(lead.Reference, StringComparison.Ordinal));
        Assert.All(emails, e => Assert.Equal(OutboxEmailStatus.Pending, e.Status));
    }

    [Fact]
    public async Task RepeatSubmissionReturnsTheFirstReference()
    {
        var email = Unique("repeat");

        var first = await SubmitAsync(Enquiry(email));
        var second = await SubmitAsync(Enquiry(email));

        Assert.Equal(first.Data!.Reference, second.Data!.Reference);
        Assert.Single(await LeadsForAsync(email));
    }

    [Fact]
    public async Task InstantSubmissionsAreRefused()
    {
        var request = Enquiry(Unique("bot"));
        request.FormToken = await factory.WithScopeAsync(sp => Task.FromResult(sp.GetRequiredService<FormGuard>().IssueToken()));

        var response = await SubmitAsync(request);

        Assert.Equal("lead.form_expired", response.Error!.Code);
        Assert.Empty(await LeadsForAsync(request.Email));
    }

    [Fact]
    public async Task HoneypotSubmissionsStoreNothing()
    {
        var request = Enquiry(Unique("honeypot"));
        request.Website = "http://spam.example";

        Assert.True((await SubmitAsync(request)).IsSuccess);
        Assert.Empty(await LeadsForAsync(request.Email));
    }

    [Fact]
    public async Task FailedCaptchaStoresNothing()
    {
        var request = Enquiry(Unique("captcha"));

        var response = await factory.WithScopeAsync(sp =>
            ActivatorUtilities.CreateInstance<SubmitLead>(sp, new RejectingCaptcha()).HandleAsync(request, "bad-token", IPAddress.Loopback, CancellationToken.None));

        Assert.Equal("lead.captcha", response.Error!.Code);
        Assert.Empty(await LeadsForAsync(request.Email));
    }

    [Fact]
    public async Task OutboxRetriesDuringAnOutageThenDelivers()
    {
        var email = Unique("outage");
        await SubmitAsync(Enquiry(email));

        // Mail provider down: the lead stays saved and its emails wait for a retry.
        var down = new FakeSender(fail: true);
        await ProcessAsync(down);
        var (_, waiting) = await LoadAsync(email);
        Assert.All(
            waiting,
            e =>
            {
                Assert.Equal(OutboxEmailStatus.Pending, e.Status);
                Assert.Equal(1, e.Attempts);
                Assert.True(e.NextAttemptAt > DateTimeOffset.UtcNow);
                Assert.Contains("provider down", e.LastError, StringComparison.Ordinal);
            });

        // Provider back: make the retry due now and run the outbox again.
        await MakeDueAsync(email);
        var up = new FakeSender(fail: false);
        await ProcessAsync(up);

        var (_, delivered) = await LoadAsync(email);
        Assert.All(delivered, e => Assert.Equal(OutboxEmailStatus.Sent, e.Status));
        Assert.Contains(up.Sent, m => m.ToAddress == email);
    }

    [Fact]
    public async Task StaffCanAssignWorkAndCloseALead()
    {
        var email = Unique("work");
        await SubmitAsync(Enquiry(email));
        var id = (await LeadsForAsync(email)).Single().Id;

        await WorkAsync(async (work, lead) => Assert.True((await work.AssignAsync(lead.Id, lead.Version, "sales@llansys.test", "admin@llansys.test", CancellationToken.None)).IsSuccess), id);
        await WorkAsync(
            async (work, lead) =>
                Assert.Equal("lead.rejected", (await work.MoveAsync(lead.Id, lead.Version, LeadStatus.Closed, null, null, "sales@llansys.test", CancellationToken.None)).Error!.Code),
            id);
        await WorkAsync(async (work, lead) => Assert.True((await work.AddNoteAsync(lead.Id, lead.Version, "Called, sending pricing.", "sales@llansys.test", CancellationToken.None)).IsSuccess), id);
        await WorkAsync(async (work, lead) => Assert.True((await work.MoveAsync(lead.Id, lead.Version, LeadStatus.Closed, LeadOutcome.Won, null, "sales@llansys.test", CancellationToken.None)).IsSuccess), id);

        var final = await factory.WithScopeAsync(sp => sp.GetRequiredService<WorkLead>().LoadAsync(id, CancellationToken.None));
        Assert.Equal(LeadStatus.Closed, final!.Status);
        Assert.Equal(LeadOutcome.Won, final.Outcome);
        Assert.Equal(["Closed: Won", "Note", "Assigned to sales@llansys.test", "Received"], final.Activity.Select(a => a.Action));
    }

    [Fact]
    public async Task StaleLeadUpdateIsRejected()
    {
        var email = Unique("stale");
        await SubmitAsync(Enquiry(email));
        var id = (await LeadsForAsync(email)).Single().Id;
        var stale = await factory.WithScopeAsync(sp => sp.GetRequiredService<WorkLead>().LoadAsync(id, CancellationToken.None));

        await WorkAsync(async (work, lead) => await work.AssignAsync(lead.Id, lead.Version, "a@llansys.test", "a@llansys.test", CancellationToken.None), id);
        var conflict = await factory.WithScopeAsync(sp =>
            sp.GetRequiredService<WorkLead>().AssignAsync(stale!.Id, stale.Version, "b@llansys.test", "b@llansys.test", CancellationToken.None));

        Assert.Equal("lead.conflict", conflict.Error!.Code);
    }

    [Theory]
    [InlineData("/contact")]
    [InlineData("/support")]
    [InlineData("/partners")]
    [InlineData("/book-demo")]
    [InlineData("/newsletter")]
    [InlineData("/privacy-request")]
    public async Task EveryFormPageRenders(string path)
    {
        var response = await factory.CreateBrowserClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("name=\"Model.FormToken\"", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private SubmitLeadRequest Support(string email)
    {
        return new()
        {
            Type = LeadType.Support,
            Name = "Test Pharmacist",
            Email = email,
            ProductSlug = "llanpos",
            Subject = "Till freezes",
            Message = "It stops after 20 items.",
            Priority = "High",
            FormToken = factory.AgedFormToken()
        };
    }

    private SubmitLeadRequest Enquiry(string email)
    {
        return new()
        {
            Type = LeadType.Enquiry,
            Name = "Test Visitor",
            Email = email,
            Message = "Which product fits a small Sacco?",
            FormToken = factory.AgedFormToken()
        };
    }

    private static string Unique(string prefix)
    {
        return $"{prefix}-{Guid.NewGuid():N}@example.test";
    }

    private Task<AppResponse<SubmitLeadResult>> SubmitAsync(SubmitLeadRequest request)
    {
        return factory.WithScopeAsync(sp => sp.GetRequiredService<SubmitLead>().HandleAsync(request, null, IPAddress.Loopback, CancellationToken.None));
    }

    private Task<int> ProcessAsync(IEmailSender sender)
    {
        return factory.WithScopeAsync(sp => ActivatorUtilities.CreateInstance<EmailOutboxProcessor>(sp, sender).ProcessDueAsync(CancellationToken.None));
    }

    private Task<bool> WorkAsync(Func<WorkLead, LeadDetailView, Task> action, Guid id)
    {
        return factory.WithScopeAsync(async sp =>
        {
            var work = sp.GetRequiredService<WorkLead>();
            await action(work, (await work.LoadAsync(id, CancellationToken.None))!);
            return true;
        });
    }

    private Task<List<Lead>> LeadsForAsync(string email)
    {
        return factory.WithScopeAsync(async sp =>
        {
            await using var db = await sp.GetRequiredService<IDbContextFactory<ApplicationDBContext>>().CreateDbContextAsync();
            return await db.Leads.AsNoTracking().Where(l => l.Email == email).ToListAsync();
        });
    }

    private Task<(Lead? Lead, List<OutboxEmail> Emails)> LoadAsync(string email)
    {
        return factory.WithScopeAsync(async sp =>
        {
            await using var db = await sp.GetRequiredService<IDbContextFactory<ApplicationDBContext>>().CreateDbContextAsync();
            var lead = await db.Leads.AsNoTracking().SingleOrDefaultAsync(l => l.Email == email);
            var emails = await db.OutboxEmails.AsNoTracking()
                .Where(e => e.ToAddress == email || e.ReplyTo == email)
                .ToListAsync();
            return (lead, emails);
        });
    }

    private Task<int> MakeDueAsync(string email)
    {
        return factory.WithScopeAsync(async sp =>
        {
            await using var db = await sp.GetRequiredService<IDbContextFactory<ApplicationDBContext>>().CreateDbContextAsync();
            return await db.OutboxEmails.Where(e => e.ToAddress == email || e.ReplyTo == email)
                .ExecuteUpdateAsync(u => u.SetProperty(e => e.NextAttemptAt, DateTimeOffset.UtcNow.AddSeconds(-1)));
        });
    }

    private sealed class FakeSender(bool fail) : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = [];

        public string ProviderName => "Fake";

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            if (fail)
            {
                throw new InvalidOperationException("provider down");
            }

            Sent.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class RejectingCaptcha : ICaptchaVerifier
    {
        public bool IsEnabled => true;

        public string? SiteKey => "test";

        public Task<bool> VerifyAsync(string? token, IPAddress? remoteIp, CancellationToken cancellationToken)
        {
            return Task.FromResult(false);
        }
    }
}
