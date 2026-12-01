using HotelBookingAPI.Common;
using HotelBookingAPI.DTOs;
using HotelBookingAPI.Models;
using HotelBookingAPI.Repositories;

namespace HotelBookingAPI.Services;

public class PaymentClaimService : IPaymentClaimService
{
    private readonly IPaymentClaimRepository _repository;
    private readonly AuditLogWriter _audit;

    public PaymentClaimService(IPaymentClaimRepository repository, AuditLogWriter audit)
    {
        _repository = repository;
        _audit = audit;
    }

    public async Task<PaymentClaimDto> SubmitAsync(int bookingId, CurrentUser user)
    {
        if (user.CustomerId == null)
            throw new UnauthorizedAccessException("Chỉ khách hàng mới có thể gửi yêu cầu thanh toán");

        var booking = await _repository.GetBookingAsync(bookingId)
            ?? throw new KeyNotFoundException("Không tìm thấy booking");
        if (booking.CustomerId != user.CustomerId)
            throw new UnauthorizedAccessException("Bạn không có quyền thao tác booking này");
        if (booking.Status != BookingStatus.Confirmed)
            throw new ArgumentException("Chỉ booking đã xác nhận mới được gửi yêu cầu thanh toán");
        var claim = new PaymentClaim
        {
            BookingId = bookingId,
            CustomerId = booking.CustomerId,
            Amount = booking.TotalPrice,
            Status = "Pending",
            CreatedAtUtc = DateTime.UtcNow
        };
        if (!await _repository.AddIfNoOpenClaimAsync(claim))
            throw new ArgumentException("Booking đã có yêu cầu thanh toán đang xử lý hoặc được xác nhận");
        await _repository.SaveChangesAsync();
        _audit.Record(user.UserId, "Customer", "PaymentClaim.Submitted", "PaymentClaim", claim.Id.ToString());
        await _repository.SaveChangesAsync();
        return ToDto(claim);
    }

    public async Task<PagedResult<PaymentClaimDto>> GetPendingAsync(int page, int pageSize)
    {
        if (page < 1 || pageSize < 1 || pageSize > 100)
            throw new ArgumentException("Phân trang không hợp lệ");
        var (items, totalItems) = await _repository.GetPendingAsync(page, pageSize);
        return new PagedResult<PaymentClaimDto>
        {
            Items = items.Select(ToDto).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalItems = totalItems
        };
    }

    public async Task<List<PaymentClaimDto>> GetBookingPaymentsAsync(int bookingId, CurrentUser user)
    {
        var booking = await _repository.GetBookingAsync(bookingId)
            ?? throw new KeyNotFoundException("Không tìm thấy booking");
        if (!user.IsOperator && user.CustomerId != booking.CustomerId)
            throw new UnauthorizedAccessException("Bạn không có quyền xem thanh toán của booking này");
        return (await _repository.GetForBookingAsync(bookingId)).Select(ToDto).ToList();
    }

    public async Task ReviewAsync(int bookingId, int claimId, bool approved, string? note, CurrentUser user)
    {
        if (!user.IsOperator)
            throw new UnauthorizedAccessException("Bạn không có quyền xử lý yêu cầu thanh toán");

        var claim = await _repository.GetForUpdateAsync(claimId)
            ?? throw new KeyNotFoundException("Không tìm thấy yêu cầu thanh toán");
        if (claim.BookingId != bookingId)
            throw new KeyNotFoundException("Không tìm thấy yêu cầu thanh toán của booking này");
        if (claim.Status != "Pending")
            throw new ArgumentException("Yêu cầu thanh toán này đã được xử lý");
        if (note?.Length > 500)
            throw new ArgumentException("Ghi chú xử lý tối đa 500 ký tự");

        var reviewedAt = DateTime.UtcNow;
        var status = approved ? "Approved" : "Rejected";
        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (!await _repository.TryReviewAsync(claimId, status, user.UserId, reviewedAt, note))
            throw new ArgumentException("Yêu cầu thanh toán này đã được xử lý");
        _audit.Record(user.UserId, user.IsAdmin ? "Admin" : "Staff", "PaymentClaim.Reviewed", "PaymentClaim", claim.Id.ToString());
        await _repository.SaveChangesAsync();
    }

    private static PaymentClaimDto ToDto(PaymentClaim claim) => new()
    {
        Id = claim.Id,
        BookingId = claim.BookingId,
        CustomerId = claim.CustomerId,
        Amount = claim.Amount,
        Status = claim.Status,
        CreatedAtUtc = claim.CreatedAtUtc,
        ReviewedAtUtc = claim.ReviewedAtUtc,
        ReviewNote = claim.ReviewNote
    };
}
