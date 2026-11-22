using System.Globalization;
using System.Net;
using System.Text;
using LlanSys.Web.Domain.Features.Notifications;

namespace LlanSys.Web.Application.Features.Notifications.Common;

/// <summary>
/// Builds branded emails. Every value that came from a visitor is HTML-encoded, so a form submission can never
/// inject markup or links into a staff member's inbox.
/// </summary>
public static class EmailTemplates
{
    public static OutboxEmail StaffAlert(
        string kind,
        string staffAddress,
        string title,
        IEnumerable<(string Label, string? Value)> fields,
        string adminUrl,
        string? replyTo,
        DateTimeOffset now)
    {
        var rows = fields.Where(f => !string.IsNullOrWhiteSpace(f.Value)).ToList();

        var html = new StringBuilder()
            .Append(Header(title))
            .Append("<table style=\"border-collapse:collapse;width:100%;font-size:14px\">");
        foreach (var (label, value) in rows)
        {
            html.Append(CultureInfo.InvariantCulture, $"<tr><td style=\"padding:6px 10px;color:#475569;vertical-align:top;width:160px\">{E(label)}</td><td style=\"padding:6px 10px;white-space:pre-wrap\">{E(value)}</td></tr>");
        }

        html.Append("</table>")
            .Append(CultureInfo.InvariantCulture, $"<p style=\"margin-top:20px\"><a href=\"{E(adminUrl)}\" style=\"background:#2563eb;color:#fff;padding:10px 16px;border-radius:999px;text-decoration:none\">Open in admin</a></p>")
            .Append(Footer("You receive this because you handle LlanSys enquiries."));

        var text = new StringBuilder().AppendLine(title).AppendLine();
        foreach (var (label, value) in rows)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"{label}: {value}");
        }

        text.AppendLine().AppendLine(CultureInfo.InvariantCulture, $"Open in admin: {adminUrl}");

        return OutboxEmail.Queue(kind, staffAddress, "LlanSys team", title, html.ToString(), text.ToString(), replyTo, now);
    }

    public static OutboxEmail Acknowledgement(
        string kind,
        string toAddress,
        string? toName,
        string subject,
        string reference,
        string bodyLine,
        DateTimeOffset now)
    {
        var greeting = string.IsNullOrWhiteSpace(toName) ? "Hello," : $"Hello {toName},";

        var html = Header(subject)
            + $"<p>{E(greeting)}</p><p>{E(bodyLine)}</p>"
            + $"<p>Your reference is <strong>{E(reference)}</strong>. Reply to this email if you need to add anything.</p>"
            + "<p>The LlanSys team</p>"
            + Footer("You receive this because you contacted LlanSys. We use your details only to respond to you.");

        var text = $"{greeting}\n\n{bodyLine}\n\nYour reference is {reference}. Reply to this email if you need to add anything.\n\nThe LlanSys team";

        return OutboxEmail.Queue(kind, toAddress, toName, subject, html, text, null, now);
    }

    /// <summary>
    /// A customer email with one button (e.g. "Sign in to your trial"). Sign-in details such as passwords are never
    /// put in email; the link opens the product's own sign-in or account set-up page.
    /// </summary>
    public static OutboxEmail CustomerAction(
        string kind,
        string toAddress,
        string? toName,
        string subject,
        IReadOnlyList<string> paragraphs,
        string? buttonText,
        string? buttonUrl,
        DateTimeOffset now)
    {
        var greeting = string.IsNullOrWhiteSpace(toName) ? "Hello," : $"Hello {toName},";
        var html = new StringBuilder(Header(subject)).Append(CultureInfo.InvariantCulture, $"<p>{E(greeting)}</p>");
        var text = new StringBuilder(greeting).Append("\n\n");
        foreach (var paragraph in paragraphs)
        {
            html.Append(CultureInfo.InvariantCulture, $"<p>{E(paragraph)}</p>");
            text.Append(paragraph).Append("\n\n");
        }

        if (buttonText is not null && buttonUrl is not null)
        {
            html.Append(CultureInfo.InvariantCulture, $"<p style=\"margin:24px 0\"><a href=\"{E(buttonUrl)}\" style=\"background:#2563eb;color:#fff;padding:12px 20px;border-radius:8px;text-decoration:none;font-weight:600\">{E(buttonText)}</a></p>")
                .Append(CultureInfo.InvariantCulture, $"<p style=\"font-size:13px;color:#64748b\">Or copy this link: {E(buttonUrl)}</p>");
            text.Append(CultureInfo.InvariantCulture, $"{buttonText}: {buttonUrl}\n\n");
        }

        html.Append("<p>The LlanSys team</p>").Append(Footer("You receive this because you requested a LlanSys free trial. Reply to this email if you need help."));
        text.Append("The LlanSys team");
        return OutboxEmail.Queue(kind, toAddress, toName, subject, html.ToString(), text.ToString(), null, now);
    }

    private static string Header(string title)
    {
        return "<div style=\"font-family:Segoe UI,Arial,sans-serif;max-width:600px;margin:0 auto;color:#0f172a\">"
            + "<p style=\"font-size:22px;font-weight:800;margin:0 0 16px\">Llan<span style=\"color:#2563eb\">Sys</span></p>"
            + $"<h1 style=\"font-size:18px;margin:0 0 16px\">{E(title)}</h1>";
    }

    private static string Footer(string reason)
    {
        return $"<p style=\"margin-top:28px;font-size:12px;color:#64748b\">{E(reason)}</p></div>";
    }

    private static string E(string? value)
    {
        return WebUtility.HtmlEncode(value ?? string.Empty);
    }
}
