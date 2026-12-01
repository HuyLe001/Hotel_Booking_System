using HotelBookingAPI.DTOs;
using HotelBookingAPI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace HotelBookingAPI.Controllers;

[Authorize(Roles = "Admin,Staff")]
[Route("api/[controller]")]
[ApiController]
public class CustomersController : ControllerBase
{
    private readonly ICustomerService _service;
    private readonly AuditLogWriter _audit;

    public CustomersController(ICustomerService service, AuditLogWriter audit)
    {
        _service = service;
        _audit = audit;
    }

    // GET: api/Customers?keyword=nguyen
    [HttpGet]
    public async Task<ActionResult<IEnumerable<CustomerDto>>> GetAll([FromQuery] string? keyword)
    {
        return Ok(await _service.GetAllAsync(keyword));
    }

    // GET: api/Customers/5
    [HttpGet("{id:int}")]
    public async Task<ActionResult<CustomerDto>> GetById(int id)
    {
        return Ok(await _service.GetByIdAsync(id));
    }

    // POST: api/Customers
    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<CustomerDto>> Create(CreateCustomerDto dto)
    {
        var created = await _service.CreateAsync(dto);
        await AuditAsync("Customer.Created", created.Id);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    // PUT: api/Customers/5
    [HttpPut("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Update(int id, UpdateCustomerDto dto)
    {
        await _service.UpdateAsync(id, dto);
        await AuditAsync("Customer.Updated", id);
        return NoContent();
    }

    // DELETE: api/Customers/5
    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(int id)
    {
        await _service.DeleteAsync(id);
        await AuditAsync("Customer.Deleted", id);
        return NoContent();
    }

    private async Task AuditAsync(string action, int customerId)
    {
        var userId = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : (int?)null;
        _audit.Record(userId, "Admin", action, "Customer", customerId.ToString());
        await _audit.SaveAsync();
    }
}