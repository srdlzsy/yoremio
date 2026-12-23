using Application.DTOs;
using Application.Interfaces;
using Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;

namespace Infrastructure.Services;

public sealed class AccountService(UserManager<ApplicationUser> users, IEmailSend email, ILogger<AccountService> logger) : IAccountService
{
    public async Task ForgotPasswordAsync(ForgotPasswordDto dto)
    {
        var user = await users.FindByEmailAsync(dto.Email.Trim());
        if (user == null || await users.IsLockedOutAsync(user)) return;
        try
        {
            var code = await users.GenerateUserTokenAsync(user, TokenOptions.DefaultEmailProvider, "PasswordRecovery");
            await email.SendEmailAsync(user.Email!, "Yoremio sifre yenileme",
                $"Sifre yenileme kodunuz: <strong>{code}</strong><br />Kod kisa sure icin gecerlidir. Bu islemi siz baslatmadiysaniz mesaji yok sayabilirsiniz.");
        }
        catch (Exception ex)
        {
            // Always return the same response, including when the mail provider is unavailable.
            logger.LogError(ex, "Sifre yenileme mesaji gonderilemedi. UserId: {UserId}", user.Id);
        }
    }

    public async Task<bool> ResetPasswordAsync(ResetPasswordDto dto)
    {
        var user = await users.FindByEmailAsync(dto.Email.Trim());
        if (user == null || await users.IsLockedOutAsync(user)) return false;
        var valid = await users.VerifyUserTokenAsync(user, TokenOptions.DefaultEmailProvider, "PasswordRecovery", dto.Code.Trim());
        if (!valid)
        {
            await users.AccessFailedAsync(user);
            return false;
        }
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var result = await users.ResetPasswordAsync(user, token, dto.NewPassword);
        if (!result.Succeeded) return false;
        await users.ResetAccessFailedCountAsync(user);
        return true;
    }

    public async Task<bool> ChangePasswordAsync(string userId, ChangePasswordDto dto)
    {
        var user = await users.FindByIdAsync(userId);
        return user != null && (await users.ChangePasswordAsync(user, dto.CurrentPassword, dto.NewPassword)).Succeeded;
    }

    public async Task LogoutAllAsync(string userId)
    {
        var user = await users.FindByIdAsync(userId) ?? throw new UnauthorizedAccessException("Kullanici bulunamadi.");
        var result = await users.UpdateSecurityStampAsync(user);
        if (!result.Succeeded) throw new InvalidOperationException("Oturumlar kapatilamadi.");
    }
}
