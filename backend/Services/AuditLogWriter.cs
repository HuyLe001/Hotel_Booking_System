using HotelBookingAPI.Data;
using HotelBookingAPI.Models;

namespace HotelBookingAPI.Services;

public class AuditLogWriter
{
    private readonly HotelDbContext _context;

    public AuditLogWriter(HotelDbContext context)
    {
        _context = context;
    }

    public void Record(int? actorUserId, string actorRole, string action, string entityType, string entityId)
    {
        _context.AuditLogs.Add(new AuditLog
        {
            ActorUserId = actorUserId,
            ActorRole = actorRole,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            CreatedAtUtc = DateTime.UtcNow
        });
    }

    public Task SaveAsync() => _context.SaveChangesAsync();
}
