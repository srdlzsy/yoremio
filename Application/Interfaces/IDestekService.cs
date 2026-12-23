using Application.DTOs;
using Domain.Models;

namespace Application.Interfaces;

public interface IDestekService
{
    Task<DestekTalepAlindiDto> OlusturAsync(string? kullaniciId, DestekTalepDto dto);
    Task<PagedResult<DestekTalepDetayDto>> ListeleAsync(string? kullaniciId, string? durum, int page, int pageSize);
    Task<DestekTalepDetayDto> DurumGuncelleAsync(string id, DestekDurumGuncelleDto dto);
}
