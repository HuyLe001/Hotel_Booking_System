using HotelBookingAPI.Models;

namespace HotelBookingAPI.Repositories;

public interface IUserRepository
{
    Task<User?> GetByUsernameAsync(string username);
    Task<User?> GetByIdAsync(int id);
    Task<bool> UsernameExistsAsync(string username);
    Task<bool> CustomerEmailExistsAsync(string email);
    Task<List<User>> GetStaffAsync();
    Task AddAsync(User user);
    void Remove(User user);
    Task SaveChangesAsync();
    Task SavePasswordAndRevokeSessionsAsync(User user, DateTime nowUtc);
}