using Domain.Entities;
using Domain.Interfaces;
using Domain.Models;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace Infrastructure.Repositories
{
    public class UrunRepository : BaseRepository<Urun>, IUrunRepository
    {
        public UrunRepository(YoremioContext context) : base(context)
        {
        }

        public async Task<Urun> EkleUrunAsync(Urun urun, List<string> resimUrlListesi, List<string> videoUrlListesi)
        {
            urun.Resimler ??= new List<UrunResim>();
            urun.Videolar ??= new List<UrunVideo>();

            foreach (var resimUrl in resimUrlListesi)
            {
                urun.Resimler.Add(new UrunResim
                {
                    Url = resimUrl,
                    UrunId = urun.Id
                });
            }

            foreach (var videoUrl in videoUrlListesi)
            {
                urun.Videolar.Add(new UrunVideo
                {
                    Url = videoUrl,
                    UrunId = urun.Id
                });
            }

            await _context.SaveChangesAsync();

            return urun;
        }

        public async Task<IReadOnlyCollection<Urun>> GetByIdsForUpdateAsync(IReadOnlyCollection<int> ids)
            => await BuildDetailsQuery(asNoTracking: false, includeRatingUsers: false).Where(u => ids.Contains(u.Id)).ToArrayAsync();

        public async Task<Urun?> GetByIdForUpdateAsync(int id)
        {
            return await BuildDetailsQuery(asNoTracking: false, includeRatingUsers: false)
                .FirstOrDefaultAsync(x => x.Id == id);
        }

        public async Task<Urun?> GetByIdAsync(int id)
        {
            return await GetByIdForUpdateAsync(id);
        }

        public override async Task<IEnumerable<Urun>> GetAllAsync()
        {
            return await BuildDetailsQuery(asNoTracking: true, includeRatingUsers: false)
                .ToListAsync();
        }

        public override async Task<IEnumerable<Urun>> FindAsync(Expression<Func<Urun, bool>> predicate)
        {
            return await BuildDetailsQuery(asNoTracking: true, includeRatingUsers: true)
                .Where(predicate)
                .ToListAsync();
        }

        public async Task<Urun?> GetByIdWithRelationsAsync(int id)
        {
            return await BuildDetailsQuery(asNoTracking: true, includeRatingUsers: true)
                .FirstOrDefaultAsync(u => u.Id == id);
        }

        public async Task IncrementViewCountAsync(int id)
        {
            await _dbSet
                .Where(u => u.Id == id)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(u => u.GoruntulenmeSayisi, u => u.GoruntulenmeSayisi + 1));
        }

        public async Task<PagedResult<Urun>> QueryAsync(UrunQuery query)
        {
            var urunler = BuildSearchQuery(query)
                .Include(u => u.Puanlar).Include(u => u.Favoriler).Include(u => u.Yorumlar.Where(y => y.AktifMi));

            var totalCount = await urunler.CountAsync();
            var items = await urunler.Skip((query.Page - 1) * query.PageSize)
                                     .Take(query.PageSize)
                                     .ToListAsync();

            return new PagedResult<Urun>
            {
                Items = items,
                Page = query.Page,
                PageSize = query.PageSize,
                TotalCount = totalCount
            };
        }

        internal IQueryable<Urun> BuildDetailsQuery(bool asNoTracking, bool includeRatingUsers)
        {
            var query = asNoTracking ? _dbSet.AsNoTracking() : _dbSet.AsQueryable();

            query = query
                .Include(u => u.Resimler)
                .Include(u => u.Videolar)
                .Include(u => u.Kategori);

            if (includeRatingUsers)
            {
                query = query
                    .Include(u => u.Puanlar)
                    .ThenInclude(p => p.Kullanici);
            }
            else
            {
                query = query.Include(u => u.Puanlar);
            }

            return query
                .Include(u => u.Favoriler)
                .Include(u => u.Satici)
                .ThenInclude(s => s.Kullanici)
                .Include(u => u.Yorumlar)
                .ThenInclude(y => y.YorumYapanKullanici)
                .AsSplitQuery();
        }

        public async Task<PagedResult<UrunListeOgesi>> QueryCardsAsync(UrunQuery query)
        {
            var filtered = BuildSearchQuery(query);
            var total = await filtered.CountAsync();
            var items = await ProjectCards(filtered.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize))
                .ToArrayAsync();
            return new PagedResult<UrunListeOgesi> { Items = items, Page = query.Page, PageSize = query.PageSize, TotalCount = total };
        }

        private static IQueryable<UrunListeOgesi> ProjectCards(IQueryable<Urun> products)
            => products.Select(u => new UrunListeOgesi
            {
                Urun = u,
                OrtalamaPuan = u.Puanlar.Any() ? u.Puanlar.Average(p => p.PuanDegeri) : 0,
                ToplamPuan = u.Puanlar.Count,
                ToplamYorum = u.Yorumlar.Count(y => y.AktifMi),
                ToplamFavori = u.Favoriler.Count
            });

        public Task<UrunListeOgesi?> GetPublicCardAsync(int id, CancellationToken cancellationToken)
            => ProjectCards(PublicCards().Include(u => u.Videolar).Where(u => u.Id == id))
                .SingleOrDefaultAsync(cancellationToken);

        public async Task<IReadOnlyList<UrunListeOgesi>> GetRelatedCardsAsync(Urun product, CancellationToken cancellationToken)
            => await ProjectCards(PublicCards()
                .Where(u => u.Id != product.Id && u.StokMiktari > 0 &&
                    (u.KategoriId == product.KategoriId || u.SaticiId == product.SaticiId))
                .OrderByDescending(u => u.KategoriId == product.KategoriId)
                .ThenByDescending(u => u.SaticiId == product.SaticiId)
                .ThenByDescending(u => u.OlusturmaTarihi)
                .ThenByDescending(u => u.Id)
                .Take(4)).ToArrayAsync(cancellationToken);

        private IQueryable<Urun> PublicCards() => PublicProducts()
            .Include(u => u.Resimler)
            .Include(u => u.Kategori)
            .Include(u => u.Satici).ThenInclude(s => s.Kullanici)
            .AsSplitQuery();

        private IQueryable<Urun> PublicProducts() => _dbSet.AsNoTracking()
            .Where(u => u.AktifMi && !u.ModerasyonEngelliMi && u.Satici.AktifMi && !u.Satici.AskiyaAlindiMi);

        public async Task<IReadOnlyCollection<(string Sehir, int UrunSayisi)>> GetActiveOriginsAsync()
        {
            var rows = await PublicProducts()
                .Select(u => string.IsNullOrWhiteSpace(u.UretimSehir) ? u.Satici.Sehir : u.UretimSehir)
                .Where(city => !string.IsNullOrWhiteSpace(city))
                .GroupBy(city => city!.Trim())
                .Select(group => new { Sehir = group.Key, UrunSayisi = group.Count() })
                .ToListAsync();
            return rows.Select(row => (row.Sehir, row.UrunSayisi)).ToArray();
        }

        internal IQueryable<Urun> BuildSearchQuery(UrunQuery query)
        {
            var minFiyat = query.MinFiyat;
            var maxFiyat = query.MaxFiyat;
            if (minFiyat.HasValue && maxFiyat.HasValue && minFiyat.Value > maxFiyat.Value)
            {
                (minFiyat, maxFiyat) = (maxFiyat, minFiyat);
            }

            var urunler = PublicCards();

            if (!string.IsNullOrWhiteSpace(query.Q))
            {
                var tokens = SearchNormalizer.Tokenize(query.Q);
                if (tokens.Count == 0) tokens = new[] { SearchNormalizer.NormalizeTurkish(query.Q) };
                foreach (var token in tokens)
                {
                    var stem = token.Length >= 5 && (token.EndsWith("i") || token.EndsWith("u") || token.EndsWith("a") || token.EndsWith("e"))
                        ? token[..^1] : token;
                    urunler = urunler.Where(u => u.AramaMetni.Contains(token) || u.AramaMetni.Contains(stem)
                        || u.Satici.AramaMetni.Contains(token) || u.Satici.AramaMetni.Contains(stem));
                }
            }

            if (!string.IsNullOrWhiteSpace(query.SaticiId))
            {
                urunler = urunler.Where(u => u.SaticiId == query.SaticiId);
            }

            if (!string.IsNullOrWhiteSpace(query.Sehir))
            {
                var sehir = query.Sehir.Trim().ToLower();
                urunler = urunler.Where(u => u.Satici.Sehir != null && u.Satici.Sehir.ToLower().Contains(sehir));
            }

            if (!string.IsNullOrWhiteSpace(query.Ilce))
            {
                var ilce = query.Ilce.Trim().ToLower();
                urunler = urunler.Where(u => u.Satici.Ilce != null && u.Satici.Ilce.ToLower().Contains(ilce));
            }

            if (!string.IsNullOrWhiteSpace(query.UretimSehir))
            {
                var uretimSehir = query.UretimSehir.Trim().Replace('İ', 'i').Replace('I', 'ı').ToLowerInvariant();
                urunler = urunler.Where(u =>
                    (string.IsNullOrWhiteSpace(u.UretimSehir) ? u.Satici.Sehir! : u.UretimSehir!)
                        .Replace("İ", "i").Replace("I", "ı").ToLower().Contains(uretimSehir));
            }

            string? normalizedDeliveryCity = string.IsNullOrWhiteSpace(query.TeslimatSehir)
                ? null
                : query.TeslimatSehir.Trim().ToLower();

            if (normalizedDeliveryCity != null)
            {
                urunler = urunler.Where(u =>
                    (u.Satici.Sehir != null && u.Satici.Sehir.ToLower().Contains(normalizedDeliveryCity)) ||
                    (u.KargoVarMi &&
                     (string.IsNullOrWhiteSpace(u.GonderimSehirleri) ||
                      u.GonderimSehirleri.ToLower().Contains("tüm türkiye") ||
                      u.GonderimSehirleri.ToLower().Contains("tum turkiye") ||
                      u.GonderimSehirleri.ToLower().Contains(normalizedDeliveryCity))));
            }

            if (query.KategoriId.HasValue)
            {
                urunler = urunler.Where(u => u.KategoriId == query.KategoriId.Value);
            }

            if (minFiyat.HasValue)
            {
                urunler = urunler.Where(u => u.Fiyat >= minFiyat.Value);
            }

            if (maxFiyat.HasValue)
            {
                urunler = urunler.Where(u => u.Fiyat <= maxFiyat.Value);
            }

            if (query.SadeceStoktaOlanlar)
            {
                urunler = urunler.Where(u => u.StokMiktari > 0);
            }

            if (query.SadeceStoguTukenenler) urunler = urunler.Where(u => u.StokMiktari <= 0);

            if (query.SadeceYeniHasat)
            {
                urunler = urunler.Where(u => u.YeniHasatMi);
            }

            if (query.SadeceEldenTeslim)
            {
                urunler = urunler.Where(u => u.EldenTeslimVarMi);
            }

            if (query.SadeceKargolu)
            {
                urunler = urunler.Where(u => u.KargoVarMi);
            }

            if (query.SadeceDogrulanmisSatici)
            {
                urunler = urunler.Where(u =>
                    u.Satici.AdminDogrulandiMi == true ||
                    (u.Satici.AdminDogrulandiMi == null &&
                     u.Satici.Kullanici != null &&
                     u.Satici.Kullanici.EmailConfirmed &&
                     !string.IsNullOrWhiteSpace(u.Satici.VergiNo) &&
                     u.Satici.IsletmeDogrulandiMi &&
                     u.Satici.UreticiDogrulandiMi));
            }

            if (query.MinOrtalamaPuan.HasValue)
            {
                var minPuan = query.MinOrtalamaPuan.Value;
                urunler = urunler.Where(u => u.Puanlar.Any() && u.Puanlar.Average(p => p.PuanDegeri) >= minPuan);
            }

            var ordered = (query.Sort ?? string.Empty).ToLowerInvariant() switch
            {
                "relevance" when normalizedDeliveryCity != null => urunler
                    .OrderByDescending(u => u.Satici.Sehir != null && u.Satici.Sehir.ToLower().Contains(normalizedDeliveryCity) ? 1 : 0)
                    .ThenByDescending(u => u.EldenTeslimVarMi && u.Satici.Sehir != null && u.Satici.Sehir.ToLower().Contains(normalizedDeliveryCity) ? 1 : 0)
                    .ThenByDescending(u => u.GonderimSehirleri != null && u.GonderimSehirleri.ToLower().Contains(normalizedDeliveryCity) ? 1 : 0)
                    .ThenByDescending(u => u.StokMiktari > 0 ? 1 : 0)
                    .ThenByDescending(u => u.Puanlar.Any() ? u.Puanlar.Average(p => p.PuanDegeri) : 0)
                    .ThenByDescending(u => u.OlusturmaTarihi),
                "relevance" => urunler
                    .OrderByDescending(u => u.StokMiktari > 0 ? 1 : 0)
                    .ThenByDescending(u => u.YeniHasatMi ? 1 : 0)
                    .ThenByDescending(u => u.Puanlar.Any() ? u.Puanlar.Average(p => p.PuanDegeri) : 0)
                    .ThenByDescending(u => u.OlusturmaTarihi),
                "price_asc" => urunler.OrderBy(u => u.Fiyat),
                "price_desc" => urunler.OrderByDescending(u => u.Fiyat),
                "name_asc" => urunler.OrderBy(u => u.Adi),
                "name_desc" => urunler.OrderByDescending(u => u.Adi),
                "top_rated" => urunler.OrderByDescending(u => u.Puanlar.Any() ? u.Puanlar.Average(p => p.PuanDegeri) : 0)
                                      .ThenByDescending(u => u.OlusturmaTarihi),
                "most_reviewed" => urunler.OrderByDescending(u => u.Yorumlar.Count)
                                         .ThenByDescending(u => u.OlusturmaTarihi),
                "most_favorited" => urunler.OrderByDescending(u => u.Favoriler.Count)
                                          .ThenByDescending(u => u.OlusturmaTarihi),
                "most_viewed" => urunler.OrderByDescending(u => u.GoruntulenmeSayisi)
                                       .ThenByDescending(u => u.OlusturmaTarihi),
                "newest" => urunler.OrderByDescending(u => u.OlusturmaTarihi),
                "oldest" => urunler.OrderBy(u => u.OlusturmaTarihi),
                _ => urunler.OrderByDescending(u => u.OlusturmaTarihi)
            };

            return ordered.ThenBy(u => u.Id);
        }

        public async Task<IReadOnlyCollection<Urun>> GetRecommendedAsync(
            IReadOnlyCollection<int> kategoriIdleri,
            IReadOnlyCollection<int> haricUrunIdleri,
            int take,
            string? tercihEdilenSehir = null,
            string? tercihEdilenIlce = null)
        {
            var effectiveTake = take <= 0 ? 12 : take;
            var result = (await BuildRecommendedQuery(kategoriIdleri, haricUrunIdleri, tercihEdilenSehir, tercihEdilenIlce)
                .Take(effectiveTake)
                .ToListAsync());

            if (result.Count >= effectiveTake)
            {
                return result;
            }

            var eksik = effectiveTake - result.Count;
            var alinanIdler = result.Select(x => x.Id).ToHashSet();
            foreach (var id in haricUrunIdleri)
            {
                alinanIdler.Add(id);
            }

            var fallback = await BuildRecommendedQuery(Array.Empty<int>(), alinanIdler, tercihEdilenSehir, tercihEdilenIlce)
                .Take(eksik)
                .ToListAsync();

            result.AddRange(fallback);
            return result;
        }

        internal IOrderedQueryable<Urun> BuildRecommendedQuery(
            IReadOnlyCollection<int> kategoriIdleri,
            IReadOnlyCollection<int> haricUrunIdleri,
            string? tercihEdilenSehir = null,
            string? tercihEdilenIlce = null)
        {
            var normalizedSehir = string.IsNullOrWhiteSpace(tercihEdilenSehir) ? null : tercihEdilenSehir.Trim().ToLower();
            var normalizedIlce = string.IsNullOrWhiteSpace(tercihEdilenIlce) ? null : tercihEdilenIlce.Trim().ToLower();

            var query = BuildDetailsQuery(asNoTracking: true, includeRatingUsers: true)
                .Where(u => u.AktifMi && !u.ModerasyonEngelliMi && u.Satici.AktifMi && !u.Satici.AskiyaAlindiMi);

            if (kategoriIdleri.Count > 0)
            {
                query = query.Where(u => kategoriIdleri.Contains(u.KategoriId));
            }

            if (haricUrunIdleri.Count > 0)
            {
                query = query.Where(u => !haricUrunIdleri.Contains(u.Id));
            }

            return OrderRecommended(query, normalizedSehir, normalizedIlce);
        }

        public async Task<IReadOnlyCollection<(string Sehir, string? Ilce)>> GetActiveSellerLocationsAsync()
        {
            var rows = await PublicProducts()
                .Where(u => !string.IsNullOrWhiteSpace(u.Satici.Sehir))
                .Select(u => new { Sehir = u.Satici.Sehir!, u.Satici.Ilce })
                .Distinct()
                .ToListAsync();

            return rows
                .Select(x => (x.Sehir.Trim(), string.IsNullOrWhiteSpace(x.Ilce) ? null : x.Ilce.Trim()))
                .ToList();
        }

        private static IOrderedQueryable<Urun> OrderRecommended(IQueryable<Urun> query, string? normalizedSehir, string? normalizedIlce)
        {
            if (normalizedSehir == null)
            {
                return query
                    .OrderByDescending(u => u.Puanlar.Any() ? u.Puanlar.Average(p => p.PuanDegeri) : 0)
                    .ThenByDescending(u => u.Yorumlar.Count(y => y.AktifMi))
                    .ThenByDescending(u => u.Favoriler.Count)
                    .ThenByDescending(u => u.OlusturmaTarihi);
            }

            return query
                .OrderByDescending(u => normalizedIlce != null && u.Satici.Ilce != null && u.Satici.Ilce.ToLower() == normalizedIlce ? 1 : 0)
                .ThenByDescending(u => u.Satici.Sehir != null && u.Satici.Sehir.ToLower() == normalizedSehir ? 1 : 0)
                .ThenByDescending(u => u.Puanlar.Any() ? u.Puanlar.Average(p => p.PuanDegeri) : 0)
                .ThenByDescending(u => u.Yorumlar.Count(y => y.AktifMi))
                .ThenByDescending(u => u.Favoriler.Count)
                .ThenByDescending(u => u.OlusturmaTarihi);
        }
    }
}
