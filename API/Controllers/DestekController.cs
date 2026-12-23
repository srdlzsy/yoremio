using Application.DTOs;
using Application.Interfaces;
using Domain.Constants;
using Domain.Models;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace API.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class DestekController : ControllerBase
    {
        private readonly IDestekService _destekService;

        public DestekController(IDestekService destekService) => _destekService = destekService;

        [AllowAnonymous]
        [EnableRateLimiting("AuthStrict")]
        [HttpPost("talep")]
        public async Task<IActionResult> TalepOlustur([FromBody] DestekTalepDto dto)
        {
            var result = await _destekService.OlusturAsync(User.FindFirstValue(ClaimTypes.NameIdentifier), dto);
            return Ok(ApiResponse<DestekTalepAlindiDto>.Ok(result, "Destek talebiniz alindi.", HttpContext.TraceIdentifier));
        }

        [Authorize]
        [HttpGet("benim")]
        public async Task<IActionResult> BenimTaleplerim(int page = 1, int pageSize = 20)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();
            var result = await _destekService.ListeleAsync(userId, null, page, pageSize);
            return Ok(ApiResponse<PagedResult<DestekTalepDetayDto>>.Ok(result));
        }

        [Authorize(Roles = ApplicationRoles.Admin)]
        [HttpGet("yonetim")]
        public async Task<IActionResult> Yonetim(string? durum = null, int page = 1, int pageSize = 20)
            => Ok(ApiResponse<PagedResult<DestekTalepDetayDto>>.Ok(await _destekService.ListeleAsync(null, durum, page, pageSize)));

        [Authorize(Roles = ApplicationRoles.Admin)]
        [HttpPatch("{id}/durum")]
        public async Task<IActionResult> DurumGuncelle(string id, [FromBody] DestekDurumGuncelleDto dto)
            => Ok(ApiResponse<DestekTalepDetayDto>.Ok(await _destekService.DurumGuncelleAsync(id, dto)));
    }
}
