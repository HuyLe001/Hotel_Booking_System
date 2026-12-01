using System.Text.RegularExpressions;
using HotelBookingAPI.DTOs;
using HotelBookingAPI.Models;
using HotelBookingAPI.Repositories;

namespace HotelBookingAPI.Services;

public class StaffService
{
    private readonly IUserRepository _users;
    private readonly AuditLogWriter _audit;

    public StaffService(IUserRepository users, AuditLogWriter audit)
    {
        _users = users;
        _audit = audit;
    }

    public async Task<List<AuthUserDto>> GetAllAsync() =>
        (await _users.GetStaffAsync()).Select(ToDto).ToList();

    public async Task<AuthUserDto> GetByIdAsync(int id)
    {
        var staff = await _users.GetByIdAsync(id);
        if (staff?.Role != "Staff")
            throw new KeyNotFoundException("Không tìm thấy tài khoản nhân viên");
        return ToDto(staff);
    }

    public async Task<AuthUserDto> CreateAsync(CreateStaffDto dto, int actorUserId)
    {
        var username = dto.Username.Trim().ToLowerInvariant();
        if (!Regex.IsMatch(username, "^[a-z0-9._-]{3,50}$"))
            throw new ArgumentException("Tên đăng nhập chỉ gồm chữ thường, số, dấu chấm, gạch dưới hoặc gạch ngang");
        AuthService.ValidatePassword(dto.Password);

        if (await _users.UsernameExistsAsync(username))
            throw new ArgumentException("Tên đăng nhập đã tồn tại");

        var staff = new User
        {
            Username = username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password),
            Role = "Staff"
        };
        await _users.AddAsync(staff);
        await _users.SaveChangesAsync();
        _audit.Record(actorUserId, "Admin", "Staff.Created", "User", staff.Id.ToString());
        await _users.SaveChangesAsync();
        return ToDto(staff);
    }

    public async Task DeleteAsync(int id, int actorUserId)
    {
        var user = await _users.GetByIdAsync(id);
        if (user == null)
            throw new KeyNotFoundException("Không tìm thấy tài khoản nhân viên");
        if (user.Role != "Staff")
            throw new ArgumentException("Chỉ được xóa tài khoản Staff qua API nhân viên");

        _users.Remove(user);
        _audit.Record(actorUserId, "Admin", "Staff.Deleted", "User", user.Id.ToString());
        await _users.SaveChangesAsync();
    }

    private static AuthUserDto ToDto(User user) => new()
    {
        Id = user.Id,
        Username = user.Username,
        Role = user.Role
    };
}
