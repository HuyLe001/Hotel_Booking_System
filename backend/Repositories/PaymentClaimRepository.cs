using HotelBookingAPI.Data;
using HotelBookingAPI.Models;
using Microsoft.EntityFrameworkCore;

namespace HotelBookingAPI.Repositories;

public class PaymentClaimRepository : IPaymentClaimRepository
{
    private readonly HotelDbContext _context;

    public PaymentClaimRepository(HotelDbContext context)
    {
        _context = context;
    }

    public async Task<Booking?> GetBookingAsync(int bookingId) =>
        await _context.Bookings.FirstOrDefaultAsync(x => x.Id == bookingId);

    public async Task<bool> HasOpenClaimAsync(int bookingId) =>
        await _context.PaymentClaims.AnyAsync(x =>
            x.BookingId == bookingId && (x.Status == "Pending" || x.Status == "Approved"));

    public async Task<bool> AddIfNoOpenClaimAsync(PaymentClaim claim)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        if (await HasOpenClaimAsync(claim.BookingId))
        {
            await transaction.RollbackAsync();
            return false;
        }

        await _context.PaymentClaims.AddAsync(claim);
        await _context.SaveChangesAsync();
        await transaction.CommitAsync();
        return true;
    }

    public async Task<(List<PaymentClaim> Items, int TotalItems)> GetPendingAsync(int page, int pageSize)
    {
        var query = _context.PaymentClaims.AsNoTracking().Where(x => x.Status == "Pending");
        var totalItems = await query.CountAsync();
        var items = await query.OrderByDescending(x => x.CreatedAtUtc)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
        return (items, totalItems);
    }

    public async Task<List<PaymentClaim>> GetForBookingAsync(int bookingId) =>
        await _context.PaymentClaims.AsNoTracking()
            .Where(x => x.BookingId == bookingId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync();

    public async Task<PaymentClaim?> GetForUpdateAsync(int claimId) =>
        await _context.PaymentClaims.FirstOrDefaultAsync(x => x.Id == claimId);

    public async Task<bool> TryReviewAsync(int claimId, string status, int reviewerUserId, DateTime reviewedAtUtc, string? note) =>
        await _context.PaymentClaims
            .Where(x => x.Id == claimId && x.Status == "Pending")
            .ExecuteUpdateAsync(updates => updates
                .SetProperty(x => x.Status, status)
                .SetProperty(x => x.ReviewedByUserId, reviewerUserId)
                .SetProperty(x => x.ReviewedAtUtc, reviewedAtUtc)
                .SetProperty(x => x.ReviewNote, note)) == 1;

    public async Task SaveChangesAsync() =>
        await _context.SaveChangesAsync();
}
