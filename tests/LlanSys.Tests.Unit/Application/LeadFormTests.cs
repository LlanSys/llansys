using LlanSys.Web.Application.Features.Leads.Public.SubmitLead;
using LlanSys.Web.Application.Features.Notifications.Common;
using LlanSys.Web.Domain.Features.Leads;
using LlanSys.Web.SharedKernel.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

namespace LlanSys.Tests.Unit.Application;

public sealed class LeadFormTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(LeadType.Enquiry)]
    [InlineData(LeadType.Support)]
    [InlineData(LeadType.Partnership)]
    [InlineData(LeadType.Demo)]
    [InlineData(LeadType.Newsletter)]
    [InlineData(LeadType.PrivacyRequest)]
    public void EachFormRejectsAnEmptySubmission(LeadType type)
    {
        var result = Validator().Validate(new SubmitLeadRequest { Type = type });

        Assert.False(result.IsValid);
    }

    [Fact]
    public void SupportNeedsProductTitlePriorityAndDescription()
    {
        var request = Base(LeadType.Support);
        Assert.False(Validator().Validate(request).IsValid);

        request.ProductSlug = "llanpos";
        request.Subject = "Till freezes";
        request.Message = "Details";
        request.Priority = "Urgent";

        Assert.True(Validator().Validate(request).IsValid);
    }

    [Fact]
    public void NewsletterNeedsOnlyEmailAndExplicitConsent()
    {
        var request = new SubmitLeadRequest { Type = LeadType.Newsletter, Email = "a@example.test" };
        Assert.False(Validator().Validate(request).IsValid);

        request.MarketingConsent = true;
        Assert.True(Validator().Validate(request).IsValid);
    }

    [Fact]
    public void PrivacyRequestNeedsKindAndIdentityConfirmation()
    {
        var request = Base(LeadType.PrivacyRequest);
        request.RequestKind = "Deletion";
        Assert.False(Validator().Validate(request).IsValid);

        request.ConfirmsIdentity = true;
        Assert.True(Validator().Validate(request).IsValid);
    }

    [Fact]
    public void DemoDateCannotBeInThePast()
    {
        var request = Base(LeadType.Demo);
        request.ProductSlug = "llaned";
        request.Organisation = "Test College";
        request.PreferredDate = "2026-11-19";
        Assert.False(Validator().Validate(request).IsValid);

        request.PreferredDate = "2026-11-25";
        Assert.True(Validator().Validate(request).IsValid);
    }

    [Fact]
    public void StaffAlertEncodesEverythingTheVisitorTyped()
    {
        var email = EmailTemplates.StaffAlert(
            "test",
            "team@llansys.test",
            "New enquiry",
            [("Message", "<script>alert(1)</script><a href=\"http://evil\">click</a>")],
            "https://llansys.test/admin/leads/1",
            "visitor@example.test",
            Now);

        Assert.DoesNotContain("<script>", email.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"http://evil\"", email.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;", email.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("<script>alert(1)</script>", email.TextBody, StringComparison.Ordinal);
        Assert.Equal("visitor@example.test", email.ReplyTo);
    }

    [Fact]
    public void FormGuardRejectsInstantTamperedAndStaleForms()
    {
        var clock = new FakeTimeProvider(Now);
        var guard = new FormGuard(new EphemeralDataProtectionProvider(), clock, new ConfigurationBuilder().Build());
        var token = guard.IssueToken();

        Assert.Equal(FormGuardResult.TooFast, guard.Check(token));

        clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(FormGuardResult.Ok, guard.Check(token));
        Assert.Equal(FormGuardResult.Invalid, guard.Check(token + "x"));
        Assert.Equal(FormGuardResult.Invalid, guard.Check(null));

        clock.Advance(TimeSpan.FromHours(5));
        Assert.Equal(FormGuardResult.Expired, guard.Check(token));
    }

    [Fact]
    public void IpHashIsStableSaltedAndNotTheAddress()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Platform:IpHashPepper"] = "pepper" }).Build();
        var guard = new FormGuard(new EphemeralDataProtectionProvider(), TimeProvider.System, config);
        var ip = System.Net.IPAddress.Parse("196.201.214.10");

        var hash = guard.HashIp(ip);

        Assert.Equal(64, hash!.Length);
        Assert.Equal(hash, guard.HashIp(ip));
        Assert.DoesNotContain("196", hash, StringComparison.Ordinal);
    }

    private static SubmitLeadValidator Validator()
    {
        return new(new FakeTimeProvider(Now));
    }

    private static SubmitLeadRequest Base(LeadType type)
    {
        return new()
        {
            Type = type,
            Name = "Jane",
            Email = "jane@example.test"
        };
    }
}
