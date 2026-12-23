using Domain.Entities;

namespace Domain.Interfaces
{
    public interface IChatMessageRepository : IBaseRepository<ChatMessage>
    {
        Task<bool> UserExistsAsync(string userId);
        Task ValidateMessageContextAsync(string senderId, string receiverId, int? urunId, int? talepId);
        Task<ChatMessage?> GetByIdWithUsersAsync(long id);
        Task<IReadOnlyCollection<ChatMessage>> GetRecentMessagesForUserAsync(string userId, int take);
        Task<IReadOnlyCollection<ChatMessage>> GetConversationMessagesAsync(string firstUserId, string secondUserId, int skip, int take, int? urunId = null, int? talepId = null);
        Task<int> GetConversationMessageCountAsync(string firstUserId, string secondUserId, int? urunId = null, int? talepId = null);
        Task<int> GetUnreadCountAsync(string receiverId, string senderId);
        Task<Dictionary<string, int>> GetUnreadCountsBySenderAsync(string receiverId);
        Task<int> MarkConversationReadAsync(string receiverId, string senderId, DateTime readAt);
    }
}
