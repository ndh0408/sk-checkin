using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SKCheckin.Application.Contracts.Services;
using WebUtility = System.Net.WebUtility;

namespace SKCheckin.Infrastructure.Services;

public class EmailService : IEmailService
{
    private readonly IConfiguration _config;
    private readonly ILogger<EmailService> _logger;

    public EmailService(IConfiguration config, ILogger<EmailService> logger)
    {
        _config = config;
        _logger = logger;
    }

    public Task SendInvitationEmailAsync(string toEmail, string fullName, string inviteUrl)
    {
        var subject = "Bạn được mời tham gia hệ thống Gia Nguyễn APT";
        var body = BuildBodyHtml(
            fullName,
            "Bạn được mời tham gia hệ thống quản lý sự kiện <strong>Gia Nguyễn APT</strong>. Bấm nút bên dưới để đặt mật khẩu và bắt đầu sử dụng.",
            "Đặt mật khẩu",
            inviteUrl,
            footerWarning: null,
            expiryText: "Link có hiệu lực trong 7 ngày. Nếu bạn không yêu cầu email này, vui lòng bỏ qua."
        );
        return SendAsync(toEmail, fullName, subject, body, "invitation");
    }

    public Task SendResetPasswordEmailAsync(string toEmail, string fullName, string resetUrl)
    {
        var subject = "Đặt lại mật khẩu - Gia Nguyễn APT";
        var body = BuildBodyHtml(
            fullName,
            "Chúng tôi nhận được yêu cầu đặt lại mật khẩu cho tài khoản của bạn. Bấm nút bên dưới để tạo mật khẩu mới.",
            "Đặt lại mật khẩu",
            resetUrl,
            footerWarning: "⚠ Nếu bạn không yêu cầu đặt lại mật khẩu, hãy bỏ qua email này. Tài khoản vẫn an toàn.",
            expiryText: "Link có hiệu lực trong 1 giờ."
        );
        return SendAsync(toEmail, fullName, subject, body, "reset password");
    }

    private async Task SendAsync(string toEmail, string fullName, string subject, string htmlBody, string emailType)
    {
        var cfg = GetSmtpConfig();
        if (cfg == null)
        {
            _logger.LogWarning("Email service not configured. Skipping {Type} email to {Email}", emailType, toEmail);
            return;
        }

        using var client = new SmtpClient(cfg.Host, cfg.Port)
        {
            Credentials = new NetworkCredential(cfg.FromEmail, cfg.Password),
            EnableSsl = true
        };

        var message = new MailMessage
        {
            From = new MailAddress(cfg.FromEmail, cfg.FromName),
            Subject = subject,
            Body = htmlBody,
            IsBodyHtml = true
        };
        message.To.Add(new MailAddress(toEmail, fullName));

        try
        {
            await client.SendMailAsync(message);
            _logger.LogInformation("{Type} email sent to {Email}", emailType, toEmail);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send {Type} email to {Email}", emailType, toEmail);
            throw;
        }
    }

    private SmtpConfig? GetSmtpConfig()
    {
        var fromEmail = _config["Email:FromEmail"];
        var password = _config["Email:Password"];
        if (string.IsNullOrWhiteSpace(fromEmail) || string.IsNullOrWhiteSpace(password))
            return null;

        var host = _config["Email:SmtpHost"] ?? "smtp.gmail.com";
        if (!int.TryParse(_config["Email:SmtpPort"] ?? "587", out var port)) port = 587;
        var fromName = _config["Email:FromName"] ?? "Gia Nguyễn APT";

        return new SmtpConfig(host, port, fromEmail, fromName, password);
    }

    private static string BuildBodyHtml(string fullName, string message, string buttonText, string buttonUrl, string? footerWarning, string expiryText)
    {
        var safeName = WebUtility.HtmlEncode(fullName);
        var safeUrl = WebUtility.HtmlEncode(buttonUrl);
        var warningBlock = string.IsNullOrEmpty(footerWarning)
            ? ""
            : $@"<p style=""color: #ef4444; font-size: 12px; font-weight: 500;"">{footerWarning}</p>";

        return $@"
<!DOCTYPE html>
<html>
<head><meta charset=""utf-8""></head>
<body style=""font-family: 'Segoe UI', Arial, sans-serif; background: #f8f9fa; padding: 40px 0;"">
  <div style=""max-width: 500px; margin: 0 auto; background: white; border-radius: 16px; overflow: hidden; box-shadow: 0 4px 24px rgba(0,0,0,0.08);"">
    <div style=""background: linear-gradient(135deg, #1a1a1a, #2a2520); padding: 32px; text-align: center;"">
      <div style=""display: inline-block; width: 56px; height: 56px; background: linear-gradient(135deg, #bea680, #d4c5a9); border-radius: 14px; line-height: 56px; color: white; font-weight: bold; font-size: 20px;"">GN</div>
      <h1 style=""color: white; margin: 16px 0 4px; font-size: 22px;"">Gia Nguyễn APT</h1>
      <p style=""color: #bea680; margin: 0; font-size: 13px;"">Event Management System</p>
    </div>
    <div style=""padding: 32px;"">
      <p style=""color: #334155; font-size: 15px; margin: 0 0 8px;"">Xin chào <strong>{safeName}</strong>,</p>
      <p style=""color: #64748b; font-size: 14px; line-height: 1.6;"">{message}</p>
      <div style=""text-align: center; margin: 28px 0;"">
        <a href=""{safeUrl}"" style=""display: inline-block; background: linear-gradient(135deg, #bea680, #a89470); color: white; text-decoration: none; padding: 14px 36px; border-radius: 12px; font-weight: 600; font-size: 15px;"">{buttonText}</a>
      </div>
      <p style=""color: #94a3b8; font-size: 12px; line-height: 1.5;"">Nếu nút không hoạt động, copy link sau vào trình duyệt:<br><a href=""{safeUrl}"" style=""color: #bea680; word-break: break-all;"">{safeUrl}</a></p>
      <hr style=""border: none; border-top: 1px solid #e2e8f0; margin: 24px 0;"">
      {warningBlock}
      <p style=""color: #cbd5e1; font-size: 11px; text-align: center;"">{expiryText}</p>
    </div>
  </div>
</body>
</html>";
    }

    private record SmtpConfig(string Host, int Port, string FromEmail, string FromName, string Password);
}
