using System.Globalization;
using System.Net;
using LlanSys.Web.Domain.Features.Notifications;

namespace LlanSys.Web.Application.Features.Staff.Common;

/// <summary>Invitation and password-reset emails. Links are single-use and expire (see token lifespan).</summary>
public static class StaffAccountEmails
{
    public static OutboxEmail Invitation(string to, string name, string invitedBy, string link, DateTimeOffset now)
    {
        return Build(
            "staff.invitation",
            to,
            name,
            "You've been invited to the LlanSys admin",
            $"{invitedBy} has invited you to the LlanSys admin. Choose a password to activate your account; you'll then set up two-factor sign-in with an authenticator app.",
            "Accept invitation",
            link,
            "This link works once and expires in 3 days. If you weren't expecting it, you can ignore this email.",
            now);
    }

    public static OutboxEmail PasswordReset(string to, string name, string link, DateTimeOffset now)
    {
        return Build(
            "staff.password-reset",
            to,
            name,
            "Reset your LlanSys admin password",
            "Someone (hopefully you) asked to reset the password for your LlanSys admin account.",
            "Choose a new password",
            link,
            "This link works once and expires in 3 days. If you didn't ask for it, ignore this email: your password stays the same.",
            now);
    }

    private static OutboxEmail Build(string kind, string to, string name, string subject, string intro, string button, string link, string footnote, DateTimeOffset now)
    {
        var html = "<div style=\"font-family:Segoe UI,Arial,sans-serif;max-width:600px;margin:0 auto;color:#0f172a\">"
            + "<p style=\"font-size:22px;font-weight:800;margin:0 0 16px\">Llan<span style=\"color:#2563eb\">Sys</span></p>"
            + string.Create(CultureInfo.InvariantCulture, $"<p>Hello {E(name)},</p><p>{E(intro)}</p>")
            + string.Create(CultureInfo.InvariantCulture, $"<p style=\"margin:24px 0\"><a href=\"{E(link)}\" style=\"background:#2563eb;color:#fff;padding:12px 18px;border-radius:999px;text-decoration:none\">{E(button)}</a></p>")
            + string.Create(CultureInfo.InvariantCulture, $"<p style=\"font-size:12px;color:#64748b\">{E(footnote)}</p></div>");

        var text = $"Hello {name},\n\n{intro}\n\n{button}: {link}\n\n{footnote}";
        return OutboxEmail.Queue(kind, to, name, subject, html, text, null, now);
    }

    private static string E(string value)
    {
        return WebUtility.HtmlEncode(value);
    }
}
