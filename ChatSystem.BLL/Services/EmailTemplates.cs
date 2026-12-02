using System.Net;
using System.Text;

namespace ChatSystem.BLL.Services
{
    public enum EmailKind
    {
        Info,
        Success,
        Warning,
        Danger
    }

    public class EmailContent
    {
        public string Subject { get; set; } = string.Empty;
        public string Html { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
    }

    // The only place that builds email HTML: table layout, inline styles only (email-client safe)
    public static class EmailTemplates
    {
        private const string Font = "Arial,Helvetica,sans-serif";

        private static string Color(EmailKind kind) => kind switch
        {
            EmailKind.Success => "#16a34a",
            EmailKind.Warning => "#d97706",
            EmailKind.Danger => "#dc2626",
            _ => "#2563eb"
        };

        private static string LightColor(EmailKind kind) => kind switch
        {
            EmailKind.Success => "#f0fdf4",
            EmailKind.Warning => "#fffbeb",
            EmailKind.Danger => "#fef2f2",
            _ => "#eff6ff"
        };

        // Every dynamic value goes through this (also used for link attributes)
        private static string Enc(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

        // Only http/https links become buttons (no javascript: links, and an empty link hides the button)
        private static bool IsValidLink(string? url) =>
            !string.IsNullOrWhiteSpace(url) &&
            (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
             url.StartsWith("https://", StringComparison.OrdinalIgnoreCase));

        private static EmailContent Build(
            EmailKind kind,
            string subject,
            string title,
            string name,
            string[] paragraphs,
            string? buttonText = null,
            string? buttonUrl = null,
            string? boxLabel = null,
            string? boxValue = null,
            bool boxIsCode = false,
            int boxPosition = 0)
        {
            var color = Color(kind);
            var showButton = buttonText != null && IsValidLink(buttonUrl);
            var year = DateTime.UtcNow.Year;
            const string footer = "This is an automated message from ChatSystem. Please do not reply to this email.";

            var html = new StringBuilder();
            html.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"></head>");
            html.Append("<body style=\"margin:0;padding:0;background-color:#f4f6f8;\">");
            html.Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"background-color:#f4f6f8;\"><tr><td align=\"center\" style=\"padding:24px 12px;\">");
            html.Append("<table role=\"presentation\" width=\"600\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"width:100%;max-width:600px;background-color:#ffffff;border:1px solid #e5e7eb;border-radius:12px;overflow:hidden;\">");

            // Header band
            html.Append($"<tr><td align=\"center\" bgcolor=\"{color}\" style=\"background-color:{color};padding:22px 24px;font-family:{Font};font-size:24px;font-weight:bold;color:#ffffff;\">ChatSystem</td></tr>");

            // Body
            html.Append("<tr><td style=\"padding:32px 28px 16px 28px;\">");
            html.Append($"<p style=\"margin:0 0 20px 0;font-family:{Font};font-size:22px;font-weight:bold;color:#111827;\">{Enc(title)}</p>");
            html.Append($"<p style=\"margin:0 0 16px 0;font-family:{Font};font-size:16px;line-height:1.6;color:#374151;\">Hi {Enc(name)},</p>");

            for (var i = 0; i < paragraphs.Length; i++)
            {
                if (boxLabel != null && i == boxPosition)
                {
                    AppendBox(html, kind, boxLabel, boxValue, boxIsCode);
                }
                html.Append($"<p style=\"margin:0 0 16px 0;font-family:{Font};font-size:16px;line-height:1.6;color:#374151;\">{Enc(paragraphs[i])}</p>");
            }
            if (boxLabel != null && boxPosition >= paragraphs.Length)
            {
                AppendBox(html, kind, boxLabel, boxValue, boxIsCode);
            }

            if (showButton)
            {
                html.Append($"<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin:24px 0 12px 0;\"><tr><td align=\"center\" bgcolor=\"{color}\" style=\"background-color:{color};border-radius:8px;\">");
                html.Append($"<a href=\"{Enc(buttonUrl)}\" target=\"_blank\" style=\"display:inline-block;padding:14px 28px;font-family:{Font};font-size:16px;font-weight:bold;color:#ffffff;text-decoration:none;border-radius:8px;\">{Enc(buttonText)}</a>");
                html.Append("</td></tr></table>");
                html.Append($"<p style=\"margin:0 0 16px 0;font-family:{Font};font-size:12px;line-height:1.5;color:#6b7280;word-break:break-all;\">If the button doesn't work, copy this link: {Enc(buttonUrl)}</p>");
            }
            html.Append("</td></tr>");

            // Footer
            html.Append($"<tr><td align=\"center\" style=\"padding:20px 28px 24px 28px;border-top:1px solid #e5e7eb;font-family:{Font};font-size:12px;line-height:1.6;color:#9ca3af;\">{Enc(footer)}<br>&copy; {year} ChatSystem</td></tr>");
            html.Append("</table></td></tr></table></body></html>");

            // Plain-text version
            var text = new StringBuilder();
            text.AppendLine("ChatSystem");
            text.AppendLine();
            text.AppendLine(title);
            text.AppendLine();
            text.AppendLine($"Hi {name},");
            text.AppendLine();
            for (var i = 0; i < paragraphs.Length; i++)
            {
                if (boxLabel != null && i == boxPosition)
                {
                    text.AppendLine($"{boxLabel}: {boxValue}");
                    text.AppendLine();
                }
                text.AppendLine(paragraphs[i]);
                text.AppendLine();
            }
            if (boxLabel != null && boxPosition >= paragraphs.Length)
            {
                text.AppendLine($"{boxLabel}: {boxValue}");
                text.AppendLine();
            }
            if (showButton)
            {
                text.AppendLine($"{buttonText}: {buttonUrl}");
                text.AppendLine();
            }
            text.AppendLine("--");
            text.AppendLine(footer);
            text.AppendLine($"(c) {year} ChatSystem");

            return new EmailContent { Subject = subject, Html = html.ToString(), Text = text.ToString() };
        }

        // A small stand-alone page (for links opened in a browser), styled like the e-mails
        public static string ResultPage(EmailKind kind, string title, string message, string? buttonText = null, string? buttonUrl = null)
        {
            var color = Color(kind);
            var html = new StringBuilder();
            html.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><title>ChatSystem</title></head>");
            html.Append("<body style=\"margin:0;padding:0;background-color:#f4f6f8;\">");
            html.Append("<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"background-color:#f4f6f8;\"><tr><td align=\"center\" style=\"padding:48px 12px;\">");
            html.Append("<table role=\"presentation\" width=\"600\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"width:100%;max-width:600px;background-color:#ffffff;border:1px solid #e5e7eb;border-radius:12px;overflow:hidden;\">");
            html.Append($"<tr><td align=\"center\" bgcolor=\"{color}\" style=\"background-color:{color};padding:22px 24px;font-family:{Font};font-size:24px;font-weight:bold;color:#ffffff;\">ChatSystem</td></tr>");
            html.Append("<tr><td style=\"padding:32px 28px;\">");
            html.Append($"<p style=\"margin:0 0 20px 0;font-family:{Font};font-size:22px;font-weight:bold;color:#111827;\">{Enc(title)}</p>");
            html.Append($"<p style=\"margin:0 0 16px 0;font-family:{Font};font-size:16px;line-height:1.6;color:#374151;\">{Enc(message)}</p>");
            if (buttonText != null && IsValidLink(buttonUrl))
            {
                html.Append($"<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin:24px 0 0 0;\"><tr><td align=\"center\" bgcolor=\"{color}\" style=\"background-color:{color};border-radius:8px;\">");
                html.Append($"<a href=\"{Enc(buttonUrl)}\" style=\"display:inline-block;padding:14px 28px;font-family:{Font};font-size:16px;font-weight:bold;color:#ffffff;text-decoration:none;border-radius:8px;\">{Enc(buttonText)}</a>");
                html.Append("</td></tr></table>");
            }
            html.Append("</td></tr>");
            html.Append($"<tr><td align=\"center\" style=\"padding:20px 28px 24px 28px;border-top:1px solid #e5e7eb;font-family:{Font};font-size:12px;color:#9ca3af;\">&copy; {DateTime.UtcNow.Year} ChatSystem</td></tr>");
            html.Append("</table></td></tr></table></body></html>");
            return html.ToString();
        }

        private static void AppendBox(StringBuilder html, EmailKind kind, string label, string? value, bool isCode)
        {
            var color = Color(kind);
            html.Append($"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" style=\"margin:8px 0 20px 0;\"><tr><td bgcolor=\"{LightColor(kind)}\" style=\"background-color:{LightColor(kind)};border-left:4px solid {color};border-radius:6px;padding:14px 16px;font-family:{Font};\">");
            html.Append($"<div style=\"font-size:11px;font-weight:bold;text-transform:uppercase;letter-spacing:1px;color:#6b7280;\">{Enc(label)}</div>");
            html.Append(isCode
                ? $"<div style=\"padding-top:8px;font-size:32px;font-weight:bold;letter-spacing:8px;text-align:center;color:#111827;\">{Enc(value)}</div>"
                : $"<div style=\"padding-top:6px;font-size:16px;line-height:1.6;color:#111827;word-break:break-word;\">{Enc(value)}</div>");
            html.Append("</td></tr></table>");
        }

        public static EmailContent PatientWelcome(string name, string confirmUrl) => Build(
            EmailKind.Info, "Confirm your ChatSystem email", "Welcome to ChatSystem", name,
            new[] { "Thanks for joining ChatSystem. Please confirm your email address to activate your account." },
            "Confirm email", confirmUrl);

        public static EmailContent DoctorRegistered(string name, string confirmUrl) => Build(
            EmailKind.Warning, "Your ChatSystem doctor application is under review", "Your application is under review", name,
            new[]
            {
                "Thank you for registering as a doctor. Please confirm your email first. Our team is now reviewing your certificate.",
                "We will email you as soon as your account is approved. This usually takes 1-2 working days."
            },
            "Confirm email", confirmUrl);

        public static EmailContent CertificateResubmitted(string name) => Build(
            EmailKind.Warning, "We received your new certificate", "We received your new certificate", name,
            new[] { "Thank you for uploading a new certificate. We will review it and email you with the result." });

        public static EmailContent DoctorApproved(string name, string? loginUrl) => Build(
            EmailKind.Success, "Your ChatSystem doctor account is approved", "Your account is approved", name,
            new[] { "Great news! An administrator reviewed your certificate and approved your account. You can now log in and start receiving patients." },
            "Log in", loginUrl);

        public static EmailContent DoctorRejected(string name, string reason) => Build(
            EmailKind.Danger, "Update on your ChatSystem doctor application", "Update on your doctor application", name,
            new[]
            {
                "Thank you for applying to join ChatSystem as a doctor. Unfortunately, we could not approve your application at this time.",
                "You can upload a new certificate from the app, and we will review it again."
            },
            boxLabel: "REASON", boxValue: reason, boxPosition: 1);

        public static EmailContent AccountDeleted(string name, string reason) => Build(
            EmailKind.Danger, "Your ChatSystem account has been deleted", "Your account has been deleted", name,
            new[]
            {
                "An administrator has deleted your ChatSystem account.",
                "Your medical records are kept. If you think this is a mistake, contact the administrator."
            },
            boxLabel: "REASON", boxValue: reason, boxPosition: 1);

        public static EmailContent AccountRestored(string name, string? loginUrl) => Build(
            EmailKind.Success, "Your ChatSystem account has been restored", "Your account has been restored", name,
            new[] { "An administrator has restored your account. You can log in again." },
            "Log in", loginUrl);

        public static EmailContent AccountBlocked(string name, string reason) => Build(
            EmailKind.Danger, "Your ChatSystem account has been blocked", "Your account has been blocked", name,
            new[] { "An administrator has blocked your ChatSystem account. You will not be able to log in until it is unblocked." },
            boxLabel: "REASON", boxValue: reason, boxPosition: 1);

        public static EmailContent AccountUnblocked(string name, string? loginUrl) => Build(
            EmailKind.Success, "Your ChatSystem account is active again", "Your account is active again", name,
            new[] { "An administrator has unblocked your account. You can use ChatSystem again." },
            "Log in", loginUrl);

        public static EmailContent AdminCreatedDoctor(string name, string? loginUrl) => Build(
            EmailKind.Success, "Your ChatSystem doctor account is ready", "Your doctor account is ready", name,
            new[]
            {
                "An administrator created a doctor account for you. Log in with this email.",
                "If you don't know your password, use 'Forgot password'."
            },
            "Log in", loginUrl);

        public static EmailContent PasswordResetCode(string name, string code, int expiresInMinutes) => Build(
            EmailKind.Info, "Your ChatSystem password reset code", "Your password reset code", name,
            new[]
            {
                "Use the code below to reset your password.",
                $"It expires in {expiresInMinutes} minutes. If you didn't request this, you can ignore this email."
            },
            boxLabel: "YOUR CODE", boxValue: code, boxIsCode: true, boxPosition: 1);

        public static EmailContent PasswordChanged(string name) => Build(
            EmailKind.Info, "Your ChatSystem password was changed", "Your password was changed", name,
            new[]
            {
                "Your ChatSystem password was just changed.",
                "If this wasn't you, reset your password immediately."
            });
    }
}
