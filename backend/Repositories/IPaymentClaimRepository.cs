using HotelBookingAPI.Models;

namespace HotelBookingAPI.Repositories;

public interface IPaymentClaimRepository
{
    Task<Booking?> GetBookingAsync(int bookingId);
    Task<bool> HasOpenClaimAsync(int bookingId);
    Task<bool> AddIfNoOpenClaimAsync(PaymentClaim claim);
    Task<(List<PaymentClaim> Items, int TotalItems)> GetPendingAsync(int page, int pageSize);
    Task<List<PaymentClaim>> GetForBookingAsync(int bookingId);
    Task<PaymentClaim?> GetForUpdateAsync(int claimId);
    Task<bool> TryReviewAsync(int claimId, string status, int reviewerUserId, DateTime reviewedAtUtc, string? note);
    Task SaveChangesAsync();
}
