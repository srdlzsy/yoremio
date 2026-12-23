using Application.DTOs;
using Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;

namespace API.Controllers;

[ApiController]
[Route("api/Auth")]
[EnableRateLimiting("AuthStrict")]
public sealed class AccountController(IAccountService accounts) : ControllerBase
{
    [AllowAnonymous, HttpPost("forgot-password")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordDto dto)
    {
        await accounts.ForgotPasswordAsync(dto);
        return Ok(ApiResponse<object>.Ok(null, "Hesabiniz varsa sifre yenileme kodu gonderildi.", HttpContext.TraceIdentifier));
    }

    [AllowAnonymous, HttpPost("reset-password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordDto dto)
        => await accounts.ResetPasswordAsync(dto)
            ? Ok(ApiResponse<object>.Ok(null, "Sifreniz yenilendi. Yeniden giris yapabilirsiniz.", HttpContext.TraceIdentifier))
            : BadRequest(ApiResponse<object>.Fail("Kod gecersiz veya suresi dolmus ya da yeni sifre kurallara uygun degil.", traceId: HttpContext.TraceIdentifier));

    [Authorize, HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordDto dto)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();
        return await accounts.ChangePasswordAsync(userId, dto)
            ? Ok(ApiResponse<object>.Ok(null, "Sifreniz degisti. Yeniden giris yapin.", HttpContext.TraceIdentifier))
            : BadRequest(ApiResponse<object>.Fail("Mevcut sifre veya yeni sifre kurallari dogrulanamadi.", traceId: HttpContext.TraceIdentifier));
    }

    [Authorize, HttpPost("logout-all")]
    public async Task<IActionResult> LogoutAll()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();
        await accounts.LogoutAllAsync(userId);
        return Ok(ApiResponse<object>.Ok(null, "Tum oturumlar kapatildi.", HttpContext.TraceIdentifier));
    }
}
