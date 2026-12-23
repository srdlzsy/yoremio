using Domain.Entities;

namespace Domain.Models;

public sealed class UrunListeOgesi
{
    public Urun Urun { get; set; } = null!;
    public double OrtalamaPuan { get; set; }
    public int ToplamPuan { get; set; }
    public int ToplamYorum { get; set; }
    public int ToplamFavori { get; set; }

    public static UrunListeOgesi FromEntity(Urun u) => new()
    {
        Urun = u, OrtalamaPuan = u.Puanlar.Count == 0 ? 0 : u.Puanlar.Average(p => p.PuanDegeri),
        ToplamPuan = u.Puanlar.Count, ToplamYorum = u.Yorumlar.Count(y => y.AktifMi), ToplamFavori = u.Favoriler.Count
    };
}
