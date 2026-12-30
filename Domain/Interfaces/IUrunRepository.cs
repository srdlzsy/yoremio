using Domain.Entities;
using Domain.Models;

namespace Domain.Interfaces
{
    public interface IUrunRepository : IBaseRepository<Urun>
    {
        Task<Urun> EkleUrunAsync(Urun urun, List<string> resimUrlListesi, List<string> videoUrlListesi);
        Task<Urun?> GetByIdForUpdateAsync(int id);
        async Task<IReadOnlyCollection<Urun>> GetByIdsForUpdateAsync(IReadOnlyCollection<int> ids)
        {
            var items = new List<Urun>();
            foreach (var id in ids) { var item = await GetByIdForUpdateAsync(id); if (item != null) items.Add(item); }
            return items;
        }
        Task<Urun?> GetByIdWithRelationsAsync(int id);
        Task<UrunListeOgesi?> GetPublicCardAsync(int id, CancellationToken cancellationToken);
        Task<IReadOnlyList<UrunListeOgesi>> GetRelatedCardsAsync(Urun product, CancellationToken cancellationToken);
        Task IncrementViewCountAsync(int id);
        Task<PagedResult<Urun>> QueryAsync(UrunQuery query);
        async Task<PagedResult<UrunListeOgesi>> QueryCardsAsync(UrunQuery query)
        {
            var result = await QueryAsync(query);
            return new PagedResult<UrunListeOgesi> { Items = result.Items.Select(UrunListeOgesi.FromEntity).ToArray(),
                Page = result.Page, PageSize = result.PageSize, TotalCount = result.TotalCount };
        }
        Task<IReadOnlyCollection<Urun>> GetRecommendedAsync(IReadOnlyCollection<int> kategoriIdleri, IReadOnlyCollection<int> haricUrunIdleri, int take, string? tercihEdilenSehir = null, string? tercihEdilenIlce = null);
        Task<IReadOnlyCollection<(string Sehir, int UrunSayisi)>> GetActiveOriginsAsync();
        Task<IReadOnlyCollection<(string Sehir, string? Ilce)>> GetActiveSellerLocationsAsync();
    }
}
