using HotelBookingAPI.Common;
using HotelBookingAPI.DTOs;
using HotelBookingAPI.Models;
using HotelBookingAPI.Repositories;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;
using System.Text.RegularExpressions;

namespace HotelBookingAPI.Services;

public class AuthService : IAuthService
{
    private readonly IUserRepository _users;
    private readonly IRefreshSessionRepository _sessions;
    private readonly IJwtTokenGenerator _jwt;
    private readonly IConfiguration _configuration;
    private readonly AuditLogWriter _audit;

    public AuthService(IUserRepository users, IRefreshSessionRepository sessions, IJwtTokenGenerator jwt, IConfiguration configuration, AuditLogWriter audit)
    {
        _users = users;
        _sessions = sessions;
        _jwt = jwt;
        _configuration = configuration;
        _audit = audit;
    }

    // Tạo Customer và User trong cùng một lần lưu
    public async Task<int> RegisterAsync(RegisterDto dto)
    {
        var username = dto.Username.Trim().ToLowerInvariant();
        var email = dto.Email.Trim().ToLowerInvariant();
        if (!Regex.IsMatch(username, "^[a-z0-9._-]{3,50}$"))
            throw new ArgumentException("Tên đăng nhập chỉ gồm chữ thường, số, dấu chấm, gạch dưới hoặc gạch ngang");
        if (!new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email))
            throw new ArgumentException("Email không hợp lệ");
        ValidatePassword(dto.Password);
        if (string.IsNullOrWhiteSpace(dto.FullName))
            throw new ArgumentException("Họ tên là bắt buộc");

        if (await _users.UsernameExistsAsync(username))
            throw new ArgumentException("Tên đăng nhập đã tồn tại");

        if (await _users.CustomerEmailExistsAsync(email))
            throw new ArgumentException("Email đã được sử dụng");

        var user = new User
        {
            Username = username,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password),
            Role = "Customer",
            Customer = new Customer
            {
                FullName = dto.FullName.Trim(),
                Email = email,
                Phone = string.IsNullOrWhiteSpace(dto.Phone) ? null : dto.Phone.Trim()
            }
        };

        await _users.AddAsync(user);
        await _users.SaveChangesAsync();

        _audit.Record(user.Id, user.Role, "Auth.Registered", "Customer", user.CustomerId!.Value.ToString());
        await _users.SaveChangesAsync();
        return user.CustomerId!.Value;
    }

    public async Task<AuthResponseDto> LoginAsync(LoginDto dto)
    {
        var user = await _users.GetByUsernameAsync(dto.Username.Trim());

        // Không tiết lộ là sai tên đăng nhập hay sai mật khẩu
        if (user == null || !BCrypt.Net.BCrypt.Verify(dto.Password, user.PasswordHash))
            throw new InvalidCredentialsException("Sai tên đăng nhập hoặc mật khẩu");

        return await CreateSessionResponseAsync(user);
    }

    public async Task<AuthResponseDto> RefreshAsync(RefreshTokenDto dto)
    {
        var now = DateTime.UtcNow;
        var refreshToken = CreateRefreshToken();
        var session = await _sessions.RotateAsync(
            HashToken(dto.RefreshToken),
            HashToken(refreshToken),
            now,
            now.AddDays(GetRefreshLifetimeDays()));

        if (session?.User == null)
            throw new InvalidCredentialsException("Refresh token không hợp lệ hoặc đã hết hạn");

        return CreateResponse(session.User, refreshToken, session.Id);
    }

    public async Task LogoutAsync(RefreshTokenDto dto)
    {
        await _sessions.RevokeAsync(HashToken(dto.RefreshToken), DateTime.UtcNow);
    }

    public Task LogoutAllAsync(int userId) =>
        _sessions.RevokeAllAsync(userId, DateTime.UtcNow);

    public async Task<AuthUserDto> GetCurrentUserAsync(int userId)
    {
        var user = await _users.GetByIdAsync(userId)
            ?? throw new KeyNotFoundException("Không tìm thấy tài khoản");
        return ToAuthUser(user);
    }

    public async Task ChangePasswordAsync(int userId, ChangePasswordDto dto)
    {
        var user = await _users.GetByIdAsync(userId)
            ?? throw new KeyNotFoundException("Không tìm thấy tài khoản");

        if (!BCrypt.Net.BCrypt.Verify(dto.CurrentPassword, user.PasswordHash))
            throw new InvalidCredentialsException("Mật khẩu hiện tại không chính xác");

        ValidatePassword(dto.NewPassword);
        if (BCrypt.Net.BCrypt.Verify(dto.NewPassword, user.PasswordHash))
            throw new ArgumentException("Mật khẩu mới phải khác mật khẩu hiện tại");

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.NewPassword);
        _audit.Record(userId, user.Role, "Auth.PasswordChanged", "User", userId.ToString());
        await _users.SavePasswordAndRevokeSessionsAsync(user, DateTime.UtcNow);
    }

    private async Task<AuthResponseDto> CreateSessionResponseAsync(User user)
    {
        var refreshToken = CreateRefreshToken();
        var now = DateTime.UtcNow;
        var session = await _sessions.AddAsync(new Models.RefreshSession
        {
            UserId = user.Id,
            TokenHash = HashToken(refreshToken),
            CreatedAtUtc = now,
            ExpiresAtUtc = now.AddDays(GetRefreshLifetimeDays())
        });
        return CreateResponse(user, refreshToken, session.Id);
    }

    private AuthResponseDto CreateResponse(User user, string refreshToken, int sessionId)
    {
        var (accessToken, expires) = _jwt.Generate(user, sessionId);
        return new AuthResponseDto
        {
            Token = accessToken,
            AccessToken = accessToken,
            RefreshToken = refreshToken,
            ExpiresAt = expires,
            Username = user.Username,
            Role = user.Role,
            User = ToAuthUser(user)
        };
    }

    private int GetRefreshLifetimeDays()
    {
        var rawValue = _configuration["Jwt:RefreshExpireDays"];
        return int.TryParse(rawValue, out var days) && days > 0
            ? days
            : throw new InvalidOperationException("Jwt:RefreshExpireDays phải là số ngày dương.");
    }

    private static AuthUserDto ToAuthUser(User user) => new()
    {
        Id = user.Id,
        Username = user.Username,
        Role = user.Role,
        CustomerId = user.CustomerId,
        FullName = user.Customer?.FullName,
        Email = user.Customer?.Email
    };

    private static string CreateRefreshToken() =>
        WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(64));

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    internal static void ValidatePassword(string password, int minimumLength = 8)
    {
        if (password.Length < minimumLength || password.Length > 72 || Encoding.UTF8.GetByteCount(password) > 72 ||
            !password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            throw new ArgumentException($"Mật khẩu phải có từ {minimumLength} đến 72 ký tự, gồm cả chữ và số");
    }
}