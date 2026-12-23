using Domain.Entities;

namespace Infrastructure.Services;

internal static class SaticiGuard
{
    public static void EnsureActive(SaticiProfili? seller)
    {
        if (seller == null || !seller.AktifMi || seller.AskiyaAlindiMi)
            throw new UnauthorizedAccessException("Bu islem icin aktif bir satici profili gereklidir.");
    }

    public static bool IsPublic(Urun product) => product.AktifMi && !product.ModerasyonEngelliMi
        && product.Satici is { AktifMi: true, AskiyaAlindiMi: false };
}
