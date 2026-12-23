using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Domain.Entities
{
    public class Urun
    {
        public int Id { get; set; }

        public string Adi { get; set; } = string.Empty;

        public string Aciklama { get; set; } = string.Empty;

        public string AramaMetni { get; set; } = string.Empty;

        public decimal Fiyat { get; set; }

        public int StokMiktari { get; set; }

        public string? BirimMiktar { get; set; }

        public string? TeslimatSecenekleri { get; set; }

        public bool YeniHasatMi { get; set; }

        public string? UretimSehir { get; set; }

        public string? UretimIlce { get; set; }

        public bool EldenTeslimVarMi { get; set; } = true;

        public bool KargoVarMi { get; set; } = true;

        public string? GonderimSehirleri { get; set; }

        public int GoruntulenmeSayisi { get; set; }

        public DateTime OlusturmaTarihi { get; set; } = DateTime.UtcNow;

        public DateTime? GuncellemeTarihi { get; set; }

        public bool AktifMi { get; set; } = true;

        public bool ModerasyonEngelliMi { get; set; }

        [System.ComponentModel.DataAnnotations.ConcurrencyCheck]
        public int Version { get; set; } = 1;

    


        // ===== KATEGORİ =====
        public int KategoriId { get; set; }

        public Kategori? Kategori { get; set; }

        // ===== SATICI (ApplicationUser ya da SaticiProfili) =====
        public string SaticiId { get; set; } = null!; // ApplicationUser.Id veya SaticiProfili.KullaniciId

      //  [JsonIgnore]
        public SaticiProfili Satici { get; set; } = null!; // SaticiProfili tablosuyla ilişki


        public List<UrunResim> Resimler { get; set; } = new();
        public List<UrunVideo> Videolar { get; set; } = new();
        public List<Yorum> Yorumlar { get; set; } = new();

        public List<Puan> Puanlar { get; set; } = new();

        public List<UrunFavori> Favoriler { get; set; } = new();


    }
}
