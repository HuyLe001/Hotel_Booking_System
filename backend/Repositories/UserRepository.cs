using HotelBookingAPI.Data;
using HotelBookingAPI.Models;
using Microsoft.EntityFrameworkCore;

namespace HotelBookingAPI.Repositories;

public class UserRepository : IUserRepository
{
    private readonly HotelDbContext _context;

    public UserRepository(HotelDbContext context)
    {
        _context = context;
    }

    public async Task<User?> GetByUsernameAsync(string username) =>
        await _context.Users
            .Include(x => x.Customer)
            .FirstOrDefaultAsync(x => x.Username.ToLower() == username.ToLower());

    public async Task<bool> UsernameExistsAsync(string username) =>
        await _context.Users.AnyAsync(x => x.Username.ToLower() == username.ToLower());

    public async Task<bool> CustomerEmailExistsAsync(string email) =>
        await _context.Customers.AnyAsync(x => x.Email.ToLower() == email.ToLower());

    public async Task<User?> GetByIdAsync(int id) =>
        await _context.Users.Include(x => x.Customer).FirstOrDefaultAsync(x => x.Id == id);

    public async Task<List<User>> GetStaffAsync() =>
        await _context.Users.AsNoTracking()
            .Where(x => x.Role == "Staff")
            .OrderBy(x => x.Username)
            .ToListAsync();

    public async Task AddAsync(User user) =>
        await _context.Users.AddAsync(user);

    public void Remove(User user) =>
        _context.Users.Remove(user);

    public async Task SaveChangesAsync() =>
        await _context.SaveChangesAsync();

    public async Task SavePasswordAndRevokeSessionsAsync(User user, DateTime nowUtc)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync();
        await _context.SaveChangesAsync();
        await _context.RefreshSessions
            .Where(x => x.UserId == user.Id && x.RevokedAtUtc == null)
            .ExecuteUpdateAsync(updates => updates.SetProperty(x => x.RevokedAtUtc, nowUtc));
        await transaction.CommitAsync();
    }
}