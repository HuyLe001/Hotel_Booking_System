using HotelBookingAPI.Data;
using HotelBookingAPI.Models;
using Microsoft.EntityFrameworkCore;

namespace HotelBookingAPI.Repositories;

public class AmenityRepository : IAmenityRepository
{
    private readonly HotelDbContext _context;

    public AmenityRepository(HotelDbContext context)
    {
        _context = context;
    }

    public async Task<List<Amenity>> GetAllAsync() =>
        await _context.Amenities.AsNoTracking().OrderBy(x => x.Name).ToListAsync();

    public async Task<Amenity?> GetByIdAsync(int id) =>
        await _context.Amenities.FirstOrDefaultAsync(x => x.Id == id);

    public async Task<bool> NameExistsAsync(string name, int? excludeId = null) =>
        await _context.Amenities.AnyAsync(x =>
            x.Name.ToLower() == name.ToLower() && (excludeId == null || x.Id != excludeId));

    public async Task<bool> IsUsedAsync(int id) =>
        await _context.Amenities.Where(x => x.Id == id).AnyAsync(x => x.Rooms.Any());

    public async Task AddAsync(Amenity amenity) =>
        await _context.Amenities.AddAsync(amenity);

    public void Remove(Amenity amenity) =>
        _context.Amenities.Remove(amenity);

    public async Task SaveChangesAsync() =>
        await _context.SaveChangesAsync();
}
