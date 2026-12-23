using Application.DTOs;
using Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Domain.Entities;
using System.Security.Claims;

namespace Infrastructure.Hubs
{
    [Authorize]
    public class ChatHub : Hub
    {
        private readonly IChatService _chatService;
        private readonly UserManager<ApplicationUser>? _users;

        public ChatHub(IChatService chatService, UserManager<ApplicationUser>? users = null)
        {
            _chatService = chatService;
            _users = users;
        }

        // SignalR method overloading desteklemez; tek SendMessage girişi kullanılır.
        public async Task SendMessage(string toUserId, string message)
        {
            var contextUserId = Context.UserIdentifier;
            if (string.IsNullOrWhiteSpace(contextUserId))
                throw new HubException("Kimlik doğrulama hatası.");

            await SendMessageInternalAsync(contextUserId, toUserId, message);
        }

        public async Task SendMessageWithContext(string toUserId, string message, int? urunId = null, int? talepId = null)
        {
            var contextUserId = Context.UserIdentifier;
            if (string.IsNullOrWhiteSpace(contextUserId))
                throw new HubException("Kimlik doğrulama hatası.");

            await SendMessageInternalAsync(contextUserId, toUserId, message, urunId, talepId);
        }

        // Eski istemciler için alternatif isimle uyumluluk metodu.
        public async Task SendMessageLegacy(string fromUserId, string toUserId, string message)
        {
            var contextUserId = Context.UserIdentifier;
            if (string.IsNullOrWhiteSpace(contextUserId))
                throw new HubException("Kimlik doğrulama hatası.");

            if (!string.IsNullOrWhiteSpace(fromUserId) && !string.Equals(contextUserId, fromUserId, StringComparison.Ordinal))
                throw new HubException("Kimlik doğrulama hatası.");

            await SendMessageInternalAsync(contextUserId, toUserId, message);
        }

        public async Task MarkConversationRead(string otherUserId)
        {
            await EnsureSessionAsync();
            var contextUserId = Context.UserIdentifier;
            if (string.IsNullOrWhiteSpace(contextUserId))
                throw new HubException("Kimlik doğrulama hatası.");

            try
            {
                var readAt = DateTime.UtcNow;
                var markedCount = await _chatService.MarkConversationReadAsync(contextUserId, otherUserId);
                var normalizedOtherUserId = otherUserId?.Trim() ?? string.Empty;

                await Clients.Caller.SendAsync("ConversationRead", normalizedOtherUserId, markedCount, readAt);

                if (markedCount > 0)
                {
                    await Clients.User(normalizedOtherUserId).SendAsync("MessagesRead", contextUserId, readAt);
                }
            }
            catch (Exception ex) when (ex is ArgumentException or UnauthorizedAccessException or KeyNotFoundException)
            {
                throw new HubException(ex.Message);
            }
        }

        private async Task SendMessageInternalAsync(string fromUserId, string toUserId, string message, int? urunId = null, int? talepId = null)
        {
            await EnsureSessionAsync();
            try
            {
                var savedMessage = await _chatService.SendMessageAsync(fromUserId, toUserId, message, urunId, talepId);
                var receiverMessage = CloneForReceiver(savedMessage);

                // Legacy events: mevcut istemciler kırılmasın.
                await Clients.User(savedMessage.ReceiverId).SendAsync("ReceiveMessage", savedMessage.SenderId, savedMessage.Message);
                await Clients.Caller.SendAsync("MessageSent", savedMessage.ReceiverId, savedMessage.Message, savedMessage.SentAt);

                // V2 events: yeni istemciler id/read state dahil tam DTO alır.
                await Clients.User(savedMessage.ReceiverId).SendAsync("ReceiveMessageV2", receiverMessage);
                await Clients.Caller.SendAsync("MessageSentV2", savedMessage);
            }
            catch (Exception ex) when (ex is ArgumentException or UnauthorizedAccessException or KeyNotFoundException)
            {
                throw new HubException(ex.Message);
            }
        }

        public async Task Typing(string toUserId)
        {
            await EnsureSessionAsync();
            var fromUserId = Context.UserIdentifier;
            toUserId = toUserId?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(fromUserId) || string.IsNullOrWhiteSpace(toUserId))
                return;

            await Clients.User(toUserId).SendAsync("Typing", fromUserId);
        }

        public override async Task OnConnectedAsync()
        {
            var userId = Context.UserIdentifier;
            if (!string.IsNullOrWhiteSpace(userId))
            {
                await Clients.Caller.SendAsync("Connected", userId);
            }

            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            await base.OnDisconnectedAsync(exception);
        }

        private async Task EnsureSessionAsync()
        {
            var id = Context.UserIdentifier;
            var stamp = Context.User?.FindFirstValue("security_stamp");
            var user = _users == null || string.IsNullOrWhiteSpace(id) ? null
                : await _users.Users.AsNoTracking().Include(u => u.SaticiProfili).FirstOrDefaultAsync(u => u.Id == id);
            if (user == null || string.IsNullOrEmpty(stamp) || user.SecurityStamp != stamp
                || (user.LockoutEnd.HasValue && user.LockoutEnd > DateTimeOffset.UtcNow)
                || (user.SaticiProfili != null && (!user.SaticiProfili.AktifMi || user.SaticiProfili.AskiyaAlindiMi)))
                throw new HubException("Oturum gecersiz. Yeniden giris yapin.");
        }

        private static ChatMessageDto CloneForReceiver(ChatMessageDto message)
        {
            return new ChatMessageDto
            {
                Id = message.Id,
                SenderId = message.SenderId,
                ReceiverId = message.ReceiverId,
                UrunId = message.UrunId,
                UrunAdi = message.UrunAdi,
                TalepId = message.TalepId,
                Message = message.Message,
                SentAt = message.SentAt,
                ReadAt = message.ReadAt,
                IsMine = false
            };
        }
    }
}
