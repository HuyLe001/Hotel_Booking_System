using HotelBookingAPI.Common;
using HotelBookingAPI.DTOs;
using HotelBookingAPI.Services;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HotelBookingAPI.Controllers;

[Authorize]
[Route("api/Bookings/{bookingId:int}")]
[ApiController]
public class BookingPaymentsController : ControllerBase
{
    private readonly IPaymentClaimService _service;

    public BookingPaymentsController(IPaymentClaimService service)
    {
        _service = service;
    }

    private CurrentUser CurrentUserInfo => new(
        User.IsInRole("Admin"),
        User.IsInRole("Staff"),
        int.TryParse(User.FindFirst("customerId")?.Value, out var customerId) ? customerId : null,
        int.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var userId) ? userId : 0);

    [HttpPost("payment-claims")]
    public async Task<ActionResult<PaymentClaimDto>> SubmitClaim(int bookingId)
    {
        var claim = await _service.SubmitAsync(bookingId, CurrentUserInfo);
        return CreatedAtAction(nameof(GetPayments), new { bookingId }, claim);
    }

    [HttpGet("payments")]
    public async Task<ActionResult<IEnumerable<PaymentClaimDto>>> GetPayments(int bookingId) =>
        Ok(await _service.GetBookingPaymentsAsync(bookingId, CurrentUserInfo));

    [Authorize(Roles = "Admin,Staff")]
    [HttpPost("payment-claims/{claimId:int}/confirm")]
    public async Task<IActionResult> Confirm(int bookingId, int claimId)
    {
        await _service.ReviewAsync(bookingId, claimId, approved: true, note: null, user: CurrentUserInfo);
        return NoContent();
    }

    [Authorize(Roles = "Admin,Staff")]
    [HttpPost("payment-claims/{claimId:int}/reject")]
    public async Task<IActionResult> Reject(int bookingId, int claimId, [FromQuery, StringLength(500)] string? note)
    {
        await _service.ReviewAsync(bookingId, claimId, approved: false, note: note, user: CurrentUserInfo);
        return NoContent();
    }
}
