using System.Reflection;
using System.Text.Json;
using System.IdentityModel.Tokens.Jwt;
using HotelBookingAPI.Common;
using HotelBookingAPI.Controllers;
using HotelBookingAPI.Data;
using HotelBookingAPI.DTOs;
using HotelBookingAPI.Middleware;
using HotelBookingAPI.Models;
using HotelBookingAPI.Repositories;
using HotelBookingAPI.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace HotelBookingAPI.Tests;

public class AuthAndBookingTests
{
    [Fact]
    public async Task PublicRegistrationIgnoresClientRoleAndCreatesCustomerAndProfile()
    {
        using var database = new TestDatabase();
        var users = new UserRepository(database.Context);
        var auth = CreateAuthService(database.Context, users);
        var dto = JsonSerializer.Deserialize<RegisterDto>(
            """{"username":"  NewCustomer ","password":"StrongPass123","fullName":" Test Person ","email":"TEST@EXAMPLE.COM","role":"Admin"}""",
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

        var customerId = await auth.RegisterAsync(dto);
        var user = await database.Context.Users.SingleAsync();

        Assert.Equal("Customer", user.Role);
        Assert.Equal("newcustomer", user.Username);
        Assert.Equal(customerId, user.CustomerId);
        Assert.Equal("test@example.com", user.Customer!.Email);
    }

    [Fact]
    public async Task StaffApiIsAdminOnlyAndCreatesOnlyStaffUsers()
    {
        using var database = new TestDatabase();
        var controllerAuthorization = typeof(StaffController).GetCustomAttribute<AuthorizeAttribute>();
        Assert.Equal("Admin", controllerAuthorization?.Roles);

        var service = new StaffService(new UserRepository(database.Context), new AuditLogWriter(database.Context));
        var created = await service.CreateAsync(
            new CreateStaffDto { Username = "  desk.agent ", Password = "StaffPass123" },
            actorUserId: 99);

        Assert.Equal("Staff", created.Role);
        Assert.Equal(new[] { "desk.agent" }, (await service.GetAllAsync()).Select(x => x.Username));
    }

    [Theory]
    [InlineData("Admin")]
    [InlineData("Customer")]
    public async Task StaffDeleteCannotDeleteOtherRoles(string role)
    {
        using var database = new TestDatabase();
        var protectedUser = new User { Username = $"protected-{role}", Role = role, PasswordHash = "not-returned" };
        database.Context.Users.Add(protectedUser);
        await database.Context.SaveChangesAsync();
        var service = new StaffService(new UserRepository(database.Context), new AuditLogWriter(database.Context));

        await Assert.ThrowsAsync<ArgumentException>(() => service.DeleteAsync(protectedUser.Id, actorUserId: 99));
        Assert.NotNull(await database.Context.Users.FindAsync(protectedUser.Id));
    }

    [Fact]
    public async Task CustomerCanOnlyReadOwnBookingAndCannotOverrideCustomerId()
    {
        using var database = new TestDatabase();
        var service = CreateBookingService(database.Context);
        var user = new CurrentUser(false, false, 1, 10);
        var checkIn = DateTime.Today.AddDays(20);
        var created = await service.CreateAsync(new CreateBookingDto
        {
            CustomerId = 2,
            RoomId = 1,
            CheckInDate = checkIn,
            CheckOutDate = checkIn.AddDays(2)
        }, user);

        Assert.Equal(1, created.CustomerId);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.GetByIdAsync(created.Id, new CurrentUser(false, false, 2, 11)));
    }

    [Fact]
    public async Task BookingRejectsInvalidDatesAndOverlappingRoomDates()
    {
        using var database = new TestDatabase();
        var service = CreateBookingService(database.Context);
        var user = new CurrentUser(false, false, 1, 10);
        var validCheckIn = DateTime.Today.AddDays(30);

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(new CreateBookingDto
        {
            RoomId = 1,
            CheckInDate = DateTime.Today.AddDays(-1),
            CheckOutDate = DateTime.Today.AddDays(1)
        }, user));

        await service.CreateAsync(new CreateBookingDto
        {
            RoomId = 1,
            CheckInDate = validCheckIn,
            CheckOutDate = validCheckIn.AddDays(2)
        }, user);

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(new CreateBookingDto
        {
            RoomId = 1,
            CheckInDate = validCheckIn.AddDays(1),
            CheckOutDate = validCheckIn.AddDays(3)
        }, user));
    }

    [Fact]
    public async Task RefreshRotatesTokenAndLogoutRevokesTheActiveToken()
    {
        using var database = new TestDatabase();
        var user = new User
        {
            Username = "session-user",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("LoginPass123"),
            Role = "Customer",
            CustomerId = 1
        };
        database.Context.Users.Add(user);
        await database.Context.SaveChangesAsync();
        var auth = CreateAuthService(database.Context, new UserRepository(database.Context));
        var login = await auth.LoginAsync(new LoginDto { Username = user.Username, Password = "LoginPass123" });
        var storedHash = await database.Context.RefreshSessions.Select(x => x.TokenHash).SingleAsync();
        var sessionId = int.Parse(new JwtSecurityTokenHandler()
            .ReadJwtToken(login.AccessToken)
            .Claims.Single(x => x.Type == "sessionId").Value);

        Assert.NotEqual(login.RefreshToken, storedHash);
        Assert.NotNull(await database.Context.RefreshSessions.FindAsync(sessionId));
        var rotated = await auth.RefreshAsync(new RefreshTokenDto { RefreshToken = login.RefreshToken });
        await Assert.ThrowsAsync<InvalidCredentialsException>(
            () => auth.RefreshAsync(new RefreshTokenDto { RefreshToken = login.RefreshToken }));

        await auth.LogoutAsync(new RefreshTokenDto { RefreshToken = rotated.RefreshToken });
        Assert.NotNull((await database.Context.RefreshSessions.AsNoTracking()
            .SingleAsync(x => x.TokenHash != storedHash)).RevokedAtUtc);
        await Assert.ThrowsAsync<InvalidCredentialsException>(
            () => auth.RefreshAsync(new RefreshTokenDto { RefreshToken = rotated.RefreshToken }));
    }

    private static AuthService CreateAuthService(HotelDbContext db, IUserRepository users)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Key"] = "test-signing-key-that-is-at-least-thirty-two-bytes",
            ["Jwt:Issuer"] = "test-issuer",
            ["Jwt:Audience"] = "test-audience",
            ["Jwt:ExpireMinutes"] = "15",
            ["Jwt:RefreshExpireDays"] = "7"
        }).Build();

        return new AuthService(users, new RefreshSessionRepository(db), new JwtTokenGenerator(configuration),
            configuration, new AuditLogWriter(db));
    }

    private static BookingService CreateBookingService(HotelDbContext db) =>
        new(new BookingRepository(db), new AuditLogWriter(db));

    private sealed class TestDatabase : IDisposable
    {
        private readonly SqliteConnection _connection = new("Data Source=:memory:");

        public TestDatabase()
        {
            _connection.Open();
            Context = new HotelDbContext(new DbContextOptionsBuilder<HotelDbContext>()
                .UseSqlite(_connection)
                .Options);
            Context.Database.EnsureCreated();
        }

        public HotelDbContext Context { get; }

        public void Dispose()
        {
            Context.Dispose();
            _connection.Dispose();
        }
    }
}
