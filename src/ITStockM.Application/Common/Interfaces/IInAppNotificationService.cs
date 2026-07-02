using ITStockM.Domain.Entities;

namespace ITStockM.Application.Common.Interfaces
{
    public interface IInAppNotificationService
    {
        Task<List<InAppNotification>> GetUserNotificationsAsync(int userId, bool unreadOnly = false, int take = 50);
        Task<int> GetUnreadCountAsync(int userId);
        Task MarkAsReadAsync(int notificationId);
        Task MarkAllAsReadAsync(int userId);
        Task<InAppNotification> CreateNotificationAsync(int userId, string title, string message, string notificationType, string? referenceType = null, int? referenceId = null);
        Task DismissNotificationAsync(int notificationId);
    }
}
