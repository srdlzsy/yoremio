using Domain.Entities;
using Domain.Interfaces;
using Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Infrastructure.Repositories
{
    public class ChatMessageRepository : BaseRepository<ChatMessage>, IChatMessageRepository
    {
        private readonly YoremioContext _dbContext;

        public ChatMessageRepository(YoremioContext context) : base(context)
        {
            _dbContext = context;
        }

        public async Task<bool> UserExistsAsync(string userId)
        {
            return await _dbContext.Users.AnyAsync(user => user.Id == userId);
        }

        public async Task ValidateMessageContextAsync(string senderId, string receiverId, int? urunId, int? talepId)
        {
            var sender = await _dbContext.Users.AsNoTracking().Include(u => u.SaticiProfili).FirstOrDefaultAsync(u => u.Id == senderId);
            if (sender == null || (sender.LockoutEnd.HasValue && sender.LockoutEnd > DateTimeOffset.UtcNow))
                throw new UnauthorizedAccessException("Gonderici hesabi aktif degil.");
            if (sender.SaticiProfili != null) Infrastructure.Services.SaticiGuard.EnsureActive(sender.SaticiProfili);
            if (urunId.HasValue)
            {
                var product = await _dbContext.Urunler.AsNoTracking().Include(u => u.Satici).FirstOrDefaultAsync(u => u.Id == urunId);
                if (product == null || !Infrastructure.Services.SaticiGuard.IsPublic(product)) throw new KeyNotFoundException("Urun bulunamadi.");
                if (product.SaticiId != senderId && product.SaticiId != receiverId)
                    throw new UnauthorizedAccessException("Mesaj taraflari urunle iliskili degil.");
            }
            if (talepId.HasValue)
            {
                var demand = await _dbContext.Talepler.AsNoTracking().Include(t => t.Urun).Include(t => t.Teklifler).Include(t => t.Eslesmeler)
                    .FirstOrDefaultAsync(t => t.Id == talepId);
                if (demand == null) throw new KeyNotFoundException("Talep bulunamadi.");
                var otherId = demand.AliciId == senderId ? receiverId : demand.AliciId == receiverId ? senderId : null;
                if (otherId == null || (demand.Urun?.SaticiId != otherId && !demand.Teklifler.Any(t => t.SaticiId == otherId) && !demand.Eslesmeler.Any(t => t.SaticiId == otherId)))
                    throw new UnauthorizedAccessException("Mesaj taraflari taleple iliskili degil.");
                if (urunId.HasValue && demand.UrunId != urunId)
                    throw new ArgumentException("Urun ve talep baglami uyusmuyor.");
            }
        }

        public async Task<ChatMessage?> GetByIdWithUsersAsync(long id)
        {
            return await _dbContext.ChatMessages
                .AsNoTracking()
                .Include(message => message.Sender)
                .Include(message => message.Receiver)
                .Include(message => message.Urun)
                .FirstOrDefaultAsync(message => message.Id == id);
        }

        public async Task<IReadOnlyCollection<ChatMessage>> GetRecentMessagesForUserAsync(string userId, int take)
        {
            return await BuildRecentMessagesQuery(userId)
                .Take(take)
                .ToListAsync();
        }

        public async Task<IReadOnlyCollection<ChatMessage>> GetConversationMessagesAsync(string firstUserId, string secondUserId, int skip, int take, int? urunId = null, int? talepId = null)
        {
            var messages = await BuildConversationMessagesQuery(firstUserId, secondUserId, urunId, talepId)
                .OrderByDescending(message => message.SentAt)
                .ThenByDescending(message => message.Id)
                .Skip(skip)
                .Take(take)
                .ToListAsync();

            return messages
                .OrderBy(message => message.SentAt)
                .ThenBy(message => message.Id)
                .ToList();
        }

        internal IQueryable<ChatMessage> BuildRecentMessagesQuery(string userId)
        {
            var lastIds = _dbContext.ChatMessages
                .Where(m => m.SenderId == userId || m.ReceiverId == userId)
                .GroupBy(m => m.SenderId == userId ? m.ReceiverId : m.SenderId)
                .Select(g => g.OrderByDescending(m => m.SentAt).ThenByDescending(m => m.Id).Select(m => m.Id).First());
            return _dbContext.ChatMessages
                .AsNoTracking()
                .Where(message => lastIds.Contains(message.Id))
                .Include(message => message.Sender)
                    .ThenInclude(user => user!.SaticiProfili)
                .Include(message => message.Receiver)
                    .ThenInclude(user => user!.SaticiProfili)
                .Include(message => message.Urun)
                .Where(message => message.SenderId == userId || message.ReceiverId == userId)
                .OrderByDescending(message => message.SentAt)
                .ThenByDescending(message => message.Id);
        }

        internal IQueryable<ChatMessage> BuildConversationMessagesQuery(string firstUserId, string secondUserId, int? urunId = null, int? talepId = null)
        {
            var query = _dbContext.ChatMessages
                .AsNoTracking()
                .Include(message => message.Urun)
                .Where(message =>
                    (message.SenderId == firstUserId && message.ReceiverId == secondUserId) ||
                    (message.SenderId == secondUserId && message.ReceiverId == firstUserId));

            if (urunId.HasValue)
            {
                query = query.Where(message => message.UrunId == urunId.Value);
            }

            if (talepId.HasValue)
            {
                query = query.Where(message => message.TalepId == talepId.Value);
            }

            return query;
        }

        public async Task<int> GetConversationMessageCountAsync(string firstUserId, string secondUserId, int? urunId = null, int? talepId = null)
        {
            var query = _dbContext.ChatMessages
                .AsNoTracking()
                .Where(message =>
                    (message.SenderId == firstUserId && message.ReceiverId == secondUserId) ||
                    (message.SenderId == secondUserId && message.ReceiverId == firstUserId));

            if (urunId.HasValue)
            {
                query = query.Where(message => message.UrunId == urunId.Value);
            }

            if (talepId.HasValue)
            {
                query = query.Where(message => message.TalepId == talepId.Value);
            }

            return await query.CountAsync();
        }

        public async Task<int> GetUnreadCountAsync(string receiverId, string senderId)
        {
            return await _dbContext.ChatMessages
                .AsNoTracking()
                .CountAsync(message =>
                    message.ReceiverId == receiverId &&
                    message.SenderId == senderId &&
                    message.ReadAt == null);
        }

        public async Task<Dictionary<string, int>> GetUnreadCountsBySenderAsync(string receiverId)
        {
            return await _dbContext.ChatMessages
                .AsNoTracking()
                .Where(message => message.ReceiverId == receiverId && message.ReadAt == null)
                .GroupBy(message => message.SenderId)
                .Select(group => new { SenderId = group.Key, Count = group.Count() })
                .ToDictionaryAsync(item => item.SenderId, item => item.Count);
        }

        public async Task<int> MarkConversationReadAsync(string receiverId, string senderId, DateTime readAt)
        {
            return await _dbContext.ChatMessages
                .Where(message =>
                    message.ReceiverId == receiverId &&
                    message.SenderId == senderId &&
                    message.ReadAt == null)
                .ExecuteUpdateAsync(setters => setters.SetProperty(message => message.ReadAt, readAt));
        }
    }
}
