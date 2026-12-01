using HotelBookingAPI.Common;
using HotelBookingAPI.DTOs;

namespace HotelBookingAPI.Services;

public interface IPaymentClaimService
{
    Task<PaymentClaimDto> SubmitAsync(int bookingId, CurrentUser user);
    Task<PagedResult<PaymentClaimDto>> GetPendingAsync(int page, int pageSize);
    Task<List<PaymentClaimDto>> GetBookingPaymentsAsync(int bookingId, CurrentUser user);
    Task ReviewAsync(int bookingId, int claimId, bool approved, string? note, CurrentUser user);
}
