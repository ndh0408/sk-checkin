namespace SKCheckin.Application.Contracts.Services;

public interface IEmailService
{
    Task SendInvitationEmailAsync(string toEmail, string fullName, string inviteUrl);
    Task SendResetPasswordEmailAsync(string toEmail, string fullName, string resetUrl);
}
