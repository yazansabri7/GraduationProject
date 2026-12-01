using ChatSystem.BLL.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;

namespace ChatSystem.BLL.Services
{
    public class EmailSender : IEmailService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<EmailSender> _logger;

        public EmailSender(IConfiguration configuration, ILogger<EmailSender> logger)
        {
            _configuration = configuration;
            _logger = logger;
        }

        // IEmailSender contract: HTML only, the text version is derived from it
        public Task SendEmailAsync(string email, string subject, string htmlMessage)
        {
            var text = WebUtility.HtmlDecode(Regex.Replace(htmlMessage, "<[^>]+>", " "));
            return SendEmailAsync(email, subject, htmlMessage, text);
        }

        public async Task SendEmailAsync(string email, string subject, string htmlMessage, string textMessage)
        {
            // Credentials come from configuration (user-secrets / environment variables), never from code
            var username = _configuration["Email:Username"];
            var password = _configuration["Email:Password"];
            var from = _configuration["Email:From"];

            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                _logger.LogWarning("Email is not configured. Set Email:Username and Email:Password (user-secrets or environment variables).");
                throw new InvalidOperationException("Email is not configured");
            }

            using var client = new SmtpClient("smtp.gmail.com", 587)
            {
                EnableSsl = true,
                UseDefaultCredentials = false,
                Credentials = new NetworkCredential(username, password)
            };

            using var message = BuildMessage(string.IsNullOrWhiteSpace(from) ? username : from, email, subject, htmlMessage, textMessage);

            await client.SendMailAsync(message);
        }

        public static MailMessage BuildMessage(string from, string to, string subject, string htmlMessage, string textMessage)
        {
            var message = new MailMessage(from, to)
            {
                Subject = subject,
                SubjectEncoding = Encoding.UTF8
            };
            // Plain text first, HTML last (the last alternative is the preferred one)
            message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(textMessage, Encoding.UTF8, "text/plain"));
            message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(htmlMessage, Encoding.UTF8, "text/html"));
            return message;
        }
    }
}
