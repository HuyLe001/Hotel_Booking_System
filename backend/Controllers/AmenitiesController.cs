using System.Security.Claims;
using HotelBookingAPI.DTOs;
using HotelBookingAPI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HotelBookingAPI.Controllers;

[Authorize(Roles = "Admin")]
[Route("api/[controller]")]
[ApiController]
public class AmenitiesController : ControllerBase
{
    private readonly AmenityService _service;

    public AmenitiesController(AmenityService service)
    {
        _service = service;
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<ActionResult<IEnumerable<AmenityDto>>> GetAll() =>
        Ok(await _service.GetAllAsync());

    [HttpPost]
    public async Task<ActionResult<AmenityDto>> Create(SaveAmenityDto dto)
    {
        var result = await _service.CreateAsync(dto, GetActorId());
        return CreatedAtAction(nameof(GetAll), result);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, SaveAmenityDto dto)
    {
        await _service.UpdateAsync(id, dto, GetActorId());
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        await _service.DeleteAsync(id, GetActorId());
        return NoContent();
    }

    private int GetActorId() =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            ? userId
            : throw new UnauthorizedAccessException("Không xác định được tài khoản hiện tại");
}
