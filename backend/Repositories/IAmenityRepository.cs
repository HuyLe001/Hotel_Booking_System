using HotelBookingAPI.Models;

namespace HotelBookingAPI.Repositories;

public interface IAmenityRepository
{
    Task<List<Amenity>> GetAllAsync();
    Task<Amenity?> GetByIdAsync(int id);
    Task<bool> NameExistsAsync(string name, int? excludeId = null);
    Task<bool> IsUsedAsync(int id);
    Task AddAsync(Amenity amenity);
    void Remove(Amenity amenity);
    Task SaveChangesAsync();
}
