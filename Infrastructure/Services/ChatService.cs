using Application.DTOs;
using Application.Interfaces;
using Domain.Constants;
using Domain.Entities;
using Domain.Interfaces;

namespace Infrastructure.Services
{
    public class ChatService : IChatService
    {
        private const int MaxMessageLength = 1000;
        private const int MaxConversationPageSize = 100;
        private const int ConversationScanLimit = int.MaxValue;

        private readonly IChatMessageRepository _chatMessageRepository;
        private readonly IBildirimService _bildirimService;

        public ChatService(IChatMessageRepository chatMessageRepository, IBildirimService bildirimService)
        {
            _chatMessageRepository = chatMessageRepository;
            _bildirimService = bildirimService;
        }

        public async Task<ChatMessageDto> SendMessageAsync(string senderId, string receiverId, string message, int? urunId = null, int? talepId = null)
        {
            senderId = senderId?.Trim() ?? string.Empty;
            receiverId = receiverId?.Trim() ?? string.Empty;
            message = message?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(senderId))
            {
                throw new UnauthorizedAccessException("Kullanıcı doğrulanamadı.");
            }

            if (string.IsNullOrWhiteSpace(receiverId))
            {
                throw new ArgumentException("Alıcı kullanıcı boş olamaz.");
            }

            if (string.Equals(senderId, receiverId, StringComparison.Ordinal))
            {
                throw new ArgumentException("Kullanıcı kendisine mesaj gönderemez.");
            }

            if (string.IsNullOrWhiteSpace(message))
            {
                throw new ArgumentException("Mesaj boş olamaz.");
            }

            if (message.Length > MaxMessageLength)
            {
                throw new ArgumentException($"Mesaj en fazla {MaxMessageLength} karakter olabilir.");
            }

            if (!await _chatMessageRepository.UserExistsAsync(receiverId))
            {
                throw new KeyNotFoundException("Alıcı kullanıcı bulunamadı.");
            }

            await _chatMessageRepository.ValidateMessageContextAsync(senderId, receiverId, urunId, talepId);

            var entity = new ChatMessage
            {
                SenderId = senderId,
                ReceiverId = receiverId,
                UrunId = urunId,
                TalepId = talepId,
                Message = message,
                SentAt = DateTime.UtcNow
            };

            await _chatMessageRepository.AddAsync(entity);
            await _chatMessageRepository.SaveChangesAsync();

            var aksiyonUrl = talepId.HasValue
                ? $"/talepler/{talepId.Value}"
                : urunId.HasValue
                    ? $"/urunler/{urunId.Value}"
                    : $"/chat/{senderId}";

            await _bildirimService.GuvenliBildirimGonderAsync(new BildirimOlusturDto
            {
                KullaniciId = receiverId,
                Tur = BildirimTurleri.Mesaj,
                Baslik = "Yeni mesaj",
                Mesaj = "Yeni bir mesajiniz var.",
                IlgiliVarlikTuru = talepId.HasValue ? "Talep" : urunId.HasValue ? "Urun" : "ChatMessage",
                IlgiliVarlikId = (talepId?.ToString() ?? urunId?.ToString() ?? entity.Id.ToString()),
                AksiyonUrl = aksiyonUrl
            });

            return MapToDto(entity, senderId);
        }

        public async Task<IReadOnlyCollection<ChatConversationDto>> GetConversationsAsync(string currentUserId)
        {
            currentUserId = ValidateUserId(currentUserId);
            var messages = await _chatMessageRepository.GetRecentMessagesForUserAsync(currentUserId, ConversationScanLimit);
            var unreadCounts = await _chatMessageRepository.GetUnreadCountsBySenderAsync(currentUserId);

            var conversations = new List<ChatConversationDto>();
            foreach (var group in messages.GroupBy(message => GetOtherUserId(message, currentUserId)))
            {
                var lastMessage = group
                    .OrderByDescending(message => message.SentAt)
                    .ThenByDescending(message => message.Id)
                    .First();

                var otherUser = string.Equals(lastMessage.SenderId, currentUserId, StringComparison.Ordinal)
                    ? lastMessage.Receiver
                    : lastMessage.Sender;

                conversations.Add(new ChatConversationDto
                {
                    UserId = group.Key,
                    UserName = otherUser?.UserName,
                    MagazaAdi = otherUser?.SaticiProfili?.MagazaAdi,
                    Email = otherUser?.Email,
                    LastMessage = lastMessage.Message,
                    LastSenderId = lastMessage.SenderId,
                    LastMessageAt = lastMessage.SentAt,
                    LastUrunId = lastMessage.UrunId,
                    LastUrunAdi = lastMessage.Urun?.Adi,
                    LastTalepId = lastMessage.TalepId,
                    UnreadCount = unreadCounts.GetValueOrDefault(group.Key, 0)
                });
            }

            return conversations
                .OrderByDescending(conversation => conversation.LastMessageAt)
                .ToList();
        }

        public async Task<ChatConversationMessagesDto> GetConversationMessagesAsync(string currentUserId, string otherUserId, int page, int pageSize, int? urunId = null, int? talepId = null)
        {
            currentUserId = ValidateUserId(currentUserId);
            otherUserId = otherUserId?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(otherUserId))
            {
                throw new ArgumentException("Konuşma kullanıcısı boş olamaz.");
            }

            if (!await _chatMessageRepository.UserExistsAsync(otherUserId))
            {
                throw new KeyNotFoundException("Konuşma kullanıcısı bulunamadı.");
            }

            var effectivePage = page < 1 ? 1 : page;
            var effectivePageSize = pageSize < 1 ? 50 : Math.Min(pageSize, MaxConversationPageSize);
            var skip = (effectivePage - 1) * effectivePageSize;

            var totalCount = await _chatMessageRepository.GetConversationMessageCountAsync(currentUserId, otherUserId, urunId, talepId);
            var messages = await _chatMessageRepository.GetConversationMessagesAsync(currentUserId, otherUserId, skip, effectivePageSize, urunId, talepId);

            return new ChatConversationMessagesDto
            {
                OtherUserId = otherUserId,
                Items = messages.Select(message => MapToDto(message, currentUserId)).ToList(),
                Page = effectivePage,
                PageSize = effectivePageSize,
                TotalCount = totalCount
            };
        }

        public async Task<int> MarkConversationReadAsync(string currentUserId, string otherUserId)
        {
            currentUserId = ValidateUserId(currentUserId);
            otherUserId = otherUserId?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(otherUserId))
            {
                throw new ArgumentException("Konuşma kullanıcısı boş olamaz.");
            }

            return await _chatMessageRepository.MarkConversationReadAsync(currentUserId, otherUserId, DateTime.UtcNow);
        }

        private static ChatMessageDto MapToDto(ChatMessage message, string currentUserId)
        {
            return new ChatMessageDto
            {
                Id = message.Id,
                SenderId = message.SenderId,
                ReceiverId = message.ReceiverId,
                UrunId = message.UrunId,
                UrunAdi = message.Urun?.Adi,
                TalepId = message.TalepId,
                Message = message.Message,
                SentAt = message.SentAt,
                ReadAt = message.ReadAt,
                IsMine = string.Equals(message.SenderId, currentUserId, StringComparison.Ordinal)
            };
        }

        private static string ValidateUserId(string userId)
        {
            userId = userId?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(userId))
            {
                throw new UnauthorizedAccessException("Kullanıcı doğrulanamadı.");
            }

            return userId;
        }

        private static string GetOtherUserId(ChatMessage message, string currentUserId)
        {
            return string.Equals(message.SenderId, currentUserId, StringComparison.Ordinal)
                ? message.ReceiverId
                : message.SenderId;
        }
    }
}
