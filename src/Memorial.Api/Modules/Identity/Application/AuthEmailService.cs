using Memorial.Api.Modules.Identity.Domain;
using Memorial.Api.Shared.Email;
using Microsoft.AspNetCore.Identity;

namespace Memorial.Api.Modules.Identity.Application;

public sealed class AuthEmailService(
    UserManager<ApplicationUser> userManager,
    IEmailSender emailSender,
    IConfiguration configuration)
{
    public async Task SendConfirmationAsync(ApplicationUser user, CancellationToken cancellationToken = default)
    {
        if (user.Email is null)
        {
            return;
        }

        var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
        var url = BuildUrl("confirm-email", user.Id, token);
        await emailSender.SendAsync(
            user.Email,
            "Подтверждение email Memorial",
            $"Подтвердите email, перейдя по ссылке:\n{url}",
            cancellationToken);
    }

    public async Task SendPasswordResetAsync(ApplicationUser user, CancellationToken cancellationToken = default)
    {
        if (user.Email is null)
        {
            return;
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var url = BuildUrl("reset-password", user.Id, token);
        await emailSender.SendAsync(
            user.Email,
            "Восстановление пароля Memorial",
            $"Сбросьте пароль, перейдя по ссылке:\n{url}",
            cancellationToken);
    }

    private string BuildUrl(string path, Guid userId, string token)
    {
        var baseUrl = configuration["PublicSite:BaseUrl"]?.TrimEnd('/') ?? string.Empty;
        return $"{baseUrl}/{path}?userId={userId}&token={Uri.EscapeDataString(token)}";
    }
}
