using Microsoft.AspNetCore.Identity.UI.Services;

namespace ChatSystem.BLL.Interfaces
{
    // IEmailSender (HTML only) still works; this adds a plain-text alternative
    public interface IEmailService : IEmailSender
    {
        Task SendEmailAsync(string email, string subject, string htmlMessage, string textMessage);
    }
}
