using HotelBookingAPI.Data;
using HotelBookingAPI.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HotelBookingAPI;

public class HotelDbContextFactory : IDesignTimeDbContextFactory<HotelDbContext>
{
    public HotelDbContext CreateDbContext(string[] args)
    {
        EnvironmentFileLoader.Load();

        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection") ??
            Environment.GetEnvironmentVariable("DATABASE_URL");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Set ConnectionStrings__DefaultConnection or DATABASE_URL for EF tooling.");

        var options = new DbContextOptionsBuilder<HotelDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        return new HotelDbContext(options);
    }
}
