using System.ComponentModel.DataAnnotations;

namespace HotelBookingAPI.DTOs;

public class AmenityDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class SaveAmenityDto
{
    [Required]
    [StringLength(80, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;
}
