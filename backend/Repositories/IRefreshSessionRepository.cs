using HotelBookingAPI.Models;

namespace HotelBookingAPI.Repositories;

public interface IRefreshSessionRepository
{
    Task<RefreshSession> AddAsync(RefreshSession session);
    Task<RefreshSession?> RotateAsync(string currentTokenHash, string replacementTokenHash, DateTime nowUtc, DateTime expiresAtUtc);
    Task RevokeAsync(string tokenHash, DateTime nowUtc);
    Task RevokeAllAsync(int userId, DateTime nowUtc);
}
