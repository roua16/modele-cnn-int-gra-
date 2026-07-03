using ITStockM.Application.Common.Interfaces;
using ITStockM.Data;
using ITStockM.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ITStockM.Infrastructure.Services
{
    public class InAppNotificationService : IInAppNotificationService
    {
        private readonly ITStockManagmentContext _context;

        public InAppNotificationService(ITStockManagmentContext context)
        {
            _context = context;
        }

        public async Task<List<InAppNotification>> GetUserNotificationsAsync(int userId, bool unreadOnly = false, int take = 50)
        {
            var query = _context.Set<InAppNotification>()
                .Where(n => n.UserId == userId);

            if (unreadOnly)
                query = query.Where(n => !n.IsRead);

            return await query
                .OrderByDescending(n => n.CreatedAt)
                .Take(take)
                .ToListAsync();
        }

        public async Task<int> GetUnreadCountAsync(int userId)
        {
            return await _context.Set<InAppNotification>()
                .CountAsync(n => n.UserId == userId && !n.IsRead && !n.IsDeleted);
        }

        public async Task MarkAsReadAsync(int notificationId)
        {
            var notification = await _context.Set<InAppNotification>().FindAsync(notificationId);
            if (notification == null) return;

            notification.IsRead = true;
            await _context.SaveChangesAsync();
        }

        public async Task MarkAllAsReadAsync(int userId)
        {
            await _context.Set<InAppNotification>()
                .Where(n => n.UserId == userId && !n.IsRead)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));
        }

        public async Task<InAppNotification> CreateNotificationAsync(int userId, string title, string message, string notificationType, string? referenceType = null, int? referenceId = null)
        {
            var notification = new InAppNotification
            {
                UserId = userId,
                Title = title,
                Message = message,
                NotificationType = notificationType,
                ReferenceType = referenceType,
                ReferenceId = referenceId,
                IsRead = false
            };

            _context.Set<InAppNotification>().Add(notification);
            await _context.SaveChangesAsync();

            return notification;
        }

        public async Task DismissNotificationAsync(int notificationId)
        {
            var notification = await _context.Set<InAppNotification>().FindAsync(notificationId);
            if (notification == null) return;

            notification.IsDeleted = true;
            await _context.SaveChangesAsync();
        }
    }
}
