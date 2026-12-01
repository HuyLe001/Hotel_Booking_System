using HotelBookingAPI.Common;
using HotelBookingAPI.DTOs;
using HotelBookingAPI.Models;
using HotelBookingAPI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HotelBookingAPI.Controllers;

[Authorize]
[Route("api/[controller]")]
[ApiController]
public class BookingsController : ControllerBase
{
    private readonly IBookingService _service;

    public BookingsController(IBookingService service)
    {
        _service = service;
    }

    // Đọc thông tin người gọi từ token
    private CurrentUser CurrentUserInfo => new(
        User.IsInRole("Admin"),
        User.IsInRole("Staff"),
        int.TryParse(User.FindFirst("customerId")?.Value, out var customerId) ? customerId : null,
        int.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var userId) ? userId : 0);

    // GET: api/Bookings?status=Pending&customerId=1&roomId=1&from=2026-11-01&to=2026-11-30
    [HttpGet]
    public async Task<ActionResult<IEnumerable<BookingDto>>> GetAll(
        [FromQuery] string? status,
        [FromQuery] int? customerId,
        [FromQuery] int? roomId,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to)
    {
        BookingStatus? parsedStatus = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<BookingStatus>(status, true, out var parsed) || !Enum.IsDefined(parsed))
                throw new ArgumentException("Trạng thái booking không hợp lệ");
            parsedStatus = parsed;
        }

        var filter = new BookingFilter
        {
            Status = parsedStatus,
            CustomerId = customerId,
            RoomId = roomId,
            From = from,
            To = to
        };

        return Ok(await _service.GetAllAsync(filter, CurrentUserInfo));
    }

    // GET: api/Bookings/5
    [HttpGet("{id:int}")]
    public async Task<ActionResult<BookingDto>> GetById(int id)
    {
        return Ok(await _service.GetByIdAsync(id, CurrentUserInfo));
    }

    // GET: api/Bookings/available-rooms?checkIn=2026-11-01&checkOut=2026-11-04&roomTypeId=1
    [AllowAnonymous]
    [HttpGet("available-rooms")]
    public async Task<ActionResult<IEnumerable<RoomDto>>> GetAvailableRooms(
        [FromQuery] DateTime checkIn,
        [FromQuery] DateTime checkOut,
        [FromQuery] int? roomTypeId)
    {
        return Ok(await _service.GetAvailableRoomsAsync(checkIn, checkOut, roomTypeId));
    }

    // POST: api/Bookings
    [HttpPost]
    public async Task<ActionResult<BookingDto>> Create(CreateBookingDto dto)
    {
        var created = await _service.CreateAsync(dto, CurrentUserInfo);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    // PUT: api/Bookings/5/dates  (chủ booking hoặc Admin, chỉ khi còn Pending)
    [HttpPut("{id:int}/dates")]
    public async Task<IActionResult> UpdateDates(int id, UpdateBookingDatesDto dto)
    {
        await _service.UpdateDatesAsync(id, dto, CurrentUserInfo);
        return NoContent();
    }

    // PUT: api/Bookings/5/confirm  (Admin hoặc Staff)
    [Authorize(Roles = "Admin,Staff")]
    [HttpPut("{id:int}/confirm")]
    public async Task<IActionResult> Confirm(int id)
    {
        await _service.ConfirmAsync(id, CurrentUserInfo);
        return NoContent();
    }

    // PUT: api/Bookings/5/cancel  (chủ booking hoặc Admin)
    [HttpPut("{id:int}/cancel")]
    public async Task<IActionResult> Cancel(int id)
    {
        await _service.CancelAsync(id, CurrentUserInfo);
        return NoContent();
    }

    // DELETE: api/Bookings/5  (chỉ Admin, chỉ xóa booking đã hủy)
    [Authorize(Roles = "Admin")]
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await _service.DeleteAsync(id, CurrentUserInfo);
        return NoContent();
    }
}