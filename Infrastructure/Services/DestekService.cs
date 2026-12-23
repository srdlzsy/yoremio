using Application.DTOs;
using Application.Interfaces;
using Domain.Entities;
using Domain.Models;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Services;

public sealed class DestekService(YoremioContext db) : IDestekService
{
    public async Task<DestekTalepAlindiDto> OlusturAsync(string? kullaniciId, DestekTalepDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Konu) || string.IsNullOrWhiteSpace(dto.Mesaj))
            throw new ArgumentException("Konu ve mesaj zorunludur.");
        var entity = new DestekTalebi
        {
            Id = $"DST-{Guid.NewGuid():N}"[..30],
            KullaniciId = kullaniciId,
            Konu = dto.Konu.Trim(), Mesaj = dto.Mesaj.Trim(),
            Email = dto.Email?.Trim(), Telefon = dto.Telefon?.Trim(), Ekran = dto.Ekran?.Trim(),
            IlgiliVarlikTuru = dto.IlgiliVarlikTuru?.Trim(), IlgiliVarlikId = dto.IlgiliVarlikId?.Trim()
        };
        db.DestekTalepleri.Add(entity);
        await db.SaveChangesAsync();
        return new DestekTalepAlindiDto { TalepId = entity.Id, AlinmaTarihi = entity.AlinmaTarihi };
    }

    public async Task<PagedResult<DestekTalepDetayDto>> ListeleAsync(string? kullaniciId, string? durum, int page, int pageSize)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
        var query = db.DestekTalepleri.AsNoTracking();
        if (kullaniciId != null) query = query.Where(x => x.KullaniciId == kullaniciId);
        if (!string.IsNullOrWhiteSpace(durum)) query = query.Where(x => x.Durum == durum);
        var total = await query.CountAsync();
        var items = await query.OrderByDescending(x => x.AlinmaTarihi).ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new DestekTalepDetayDto
            {
                TalepId = x.Id, AlinmaTarihi = x.AlinmaTarihi, KullaniciId = x.KullaniciId,
                Konu = x.Konu, Mesaj = x.Mesaj, Email = x.Email, Telefon = x.Telefon, Ekran = x.Ekran,
                IlgiliVarlikTuru = x.IlgiliVarlikTuru, IlgiliVarlikId = x.IlgiliVarlikId,
                Durum = x.Durum, YoneticiNotu = kullaniciId == null ? x.YoneticiNotu : null, GuncellemeTarihi = x.GuncellemeTarihi
            }).ToArrayAsync();
        return new PagedResult<DestekTalepDetayDto> { Items = items, Page = page, PageSize = pageSize, TotalCount = total };
    }

    public async Task<DestekTalepDetayDto> DurumGuncelleAsync(string id, DestekDurumGuncelleDto dto)
    {
        if (dto.Durum is not ("ACIK" or "ISLEMDE" or "COZULDU")) throw new ArgumentException("Gecersiz destek durumu.");
        var entity = await db.DestekTalepleri.FindAsync(id) ?? throw new KeyNotFoundException("Destek talebi bulunamadi.");
        entity.Durum = dto.Durum; entity.YoneticiNotu = dto.YoneticiNotu?.Trim();
        entity.GuncellemeTarihi = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return new DestekTalepDetayDto
        {
            TalepId = entity.Id, AlinmaTarihi = entity.AlinmaTarihi, KullaniciId = entity.KullaniciId,
            Konu = entity.Konu, Mesaj = entity.Mesaj, Email = entity.Email, Telefon = entity.Telefon,
            Ekran = entity.Ekran, IlgiliVarlikTuru = entity.IlgiliVarlikTuru, IlgiliVarlikId = entity.IlgiliVarlikId,
            Durum = entity.Durum, YoneticiNotu = entity.YoneticiNotu, GuncellemeTarihi = entity.GuncellemeTarihi
        };
    }
}
