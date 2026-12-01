using HotelBookingAPI.Data;
using HotelBookingAPI.Models;
using Microsoft.EntityFrameworkCore;

namespace HotelBookingAPI.Repositories;

public class RefreshSessionRepository : IRefreshSessionRepository
{
    private readonly HotelDbContext _context;

    public RefreshSessionRepository(HotelDbContext context)
    {
        _context = context;
    }

    public async Task<RefreshSession> AddAsync(RefreshSession session)
    {
        await _context.RefreshSessions.AddAsync(session);
        await _context.SaveChangesAsync();
        return session;
    }

    public async Task<RefreshSession?> RotateAsync(string currentTokenHash, string replacementTokenHash, DateTime nowUtc, DateTime expiresAtUtc)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync();
        var session = await _context.RefreshSessions
            .AsNoTracking()
            .Include(x => x.User)
            .FirstOrDefaultAsync(x =>
                x.TokenHash == currentTokenHash &&
                x.RevokedAtUtc == null &&
                x.ExpiresAtUtc > nowUtc);

        if (session?.User == null)
        {
            await transaction.RollbackAsync();
            return null;
        }

        var updated = await _context.RefreshSessions
            .Where(x => x.Id == session.Id && x.RevokedAtUtc == null && x.ExpiresAtUtc > nowUtc)
            .ExecuteUpdateAsync(updates => updates
                .SetProperty(x => x.RevokedAtUtc, nowUtc)
                .SetProperty(x => x.ReplacedByTokenHash, replacementTokenHash));

        if (updated != 1)
        {
            await transaction.RollbackAsync();
            return null;
        }

        var replacementSession = new RefreshSession
        {
            UserId = session.UserId,
            TokenHash = replacementTokenHash,
            CreatedAtUtc = nowUtc,
            ExpiresAtUtc = expiresAtUtc
        };
        await _context.RefreshSessions.AddAsync(replacementSession);
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        replacementSession.User = session.User;
        return replacementSession;
    }

    public async Task RevokeAsync(string tokenHash, DateTime nowUtc)
    {
        await _context.RefreshSessions
            .Where(x => x.TokenHash == tokenHash && x.RevokedAtUtc == null)
            .ExecuteUpdateAsync(updates => updates.SetProperty(x => x.RevokedAtUtc, nowUtc));
    }

    public async Task RevokeAllAsync(int userId, DateTime nowUtc)
    {
        await _context.RefreshSessions
            .Where(x => x.UserId == userId && x.RevokedAtUtc == null)
            .ExecuteUpdateAsync(updates => updates.SetProperty(x => x.RevokedAtUtc, nowUtc));
    }
}
