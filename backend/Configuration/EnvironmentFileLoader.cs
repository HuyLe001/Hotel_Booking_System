namespace HotelBookingAPI.Configuration;

public static class EnvironmentFileLoader
{
    public static void Load()
    {
        for (var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
             directory != null;
             directory = directory.Parent)
        {
            var candidates = new[]
            {
                Path.Combine(directory.FullName, ".env"),
                Path.Combine(directory.FullName, "backend", ".env"),
                Path.Combine(directory.FullName, "HotelBookingAPI", ".env")
            };
            var envFile = candidates.FirstOrDefault(File.Exists);
            if (envFile == null)
                continue;

            DotNetEnv.Env.Load(envFile);
            return;
        }
    }
}
