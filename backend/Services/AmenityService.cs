using HotelBookingAPI.DTOs;
using HotelBookingAPI.Models;
using HotelBookingAPI.Repositories;

namespace HotelBookingAPI.Services;

public class AmenityService
{
    private readonly IAmenityRepository _repository;
    private readonly AuditLogWriter _audit;

    public AmenityService(IAmenityRepository repository, AuditLogWriter audit)
    {
        _repository = repository;
        _audit = audit;
    }

    public async Task<List<AmenityDto>> GetAllAsync() =>
        (await _repository.GetAllAsync()).Select(ToDto).ToList();

    public async Task<AmenityDto> CreateAsync(SaveAmenityDto dto, int actorUserId)
    {
        var name = dto.Name.Trim();
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Tên tiện nghi là bắt buộc");
        if (await _repository.NameExistsAsync(name))
            throw new ArgumentException("Tên tiện nghi đã tồn tại");

        var amenity = new Amenity { Name = name };
        await _repository.AddAsync(amenity);
        await _repository.SaveChangesAsync();
        _audit.Record(actorUserId, "Admin", "Amenity.Created", "Amenity", amenity.Id.ToString());
        await _repository.SaveChangesAsync();
        return ToDto(amenity);
    }

    public async Task UpdateAsync(int id, SaveAmenityDto dto, int actorUserId)
    {
        var amenity = await _repository.GetByIdAsync(id)
            ?? throw new KeyNotFoundException("Không tìm thấy tiện nghi");
        var name = dto.Name.Trim();
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Tên tiện nghi là bắt buộc");
        if (await _repository.NameExistsAsync(name, id))
            throw new ArgumentException("Tên tiện nghi đã tồn tại");

        amenity.Name = name;
        _audit.Record(actorUserId, "Admin", "Amenity.Updated", "Amenity", id.ToString());
        await _repository.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id, int actorUserId)
    {
        var amenity = await _repository.GetByIdAsync(id)
            ?? throw new KeyNotFoundException("Không tìm thấy tiện nghi");
        if (await _repository.IsUsedAsync(id))
            throw new ArgumentException("Không thể xóa tiện nghi đang được gán cho phòng");

        _repository.Remove(amenity);
        _audit.Record(actorUserId, "Admin", "Amenity.Deleted", "Amenity", id.ToString());
        await _repository.SaveChangesAsync();
    }

    private static AmenityDto ToDto(Amenity x) => new() { Id = x.Id, Name = x.Name };
}
