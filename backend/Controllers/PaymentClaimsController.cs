using HotelBookingAPI.Common;
using HotelBookingAPI.DTOs;
using HotelBookingAPI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HotelBookingAPI.Controllers;

[Authorize(Roles = "Admin,Staff")]
[Route("api/[controller]")]
[ApiController]
public class PaymentClaimsController : ControllerBase
{
    private readonly IPaymentClaimService _service;

    public PaymentClaimsController(IPaymentClaimService service)
    {
        _service = service;
    }

    [HttpGet("pending")]
    public async Task<ActionResult<PagedResult<PaymentClaimDto>>> GetPending([FromQuery] PagingQuery query) =>
        Ok(await _service.GetPendingAsync(query.Page, query.PageSize));
}
