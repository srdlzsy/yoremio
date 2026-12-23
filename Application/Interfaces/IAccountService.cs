using Application.DTOs;

namespace Application.Interfaces;

public interface IAccountService
{
    Task ForgotPasswordAsync(ForgotPasswordDto dto);
    Task<bool> ResetPasswordAsync(ResetPasswordDto dto);
    Task<bool> ChangePasswordAsync(string userId, ChangePasswordDto dto);
    Task LogoutAllAsync(string userId);
}
