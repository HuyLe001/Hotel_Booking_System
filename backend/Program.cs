using System.Text;
using System.Text.Json.Serialization;
using System.Security.Claims;
using HotelBookingAPI.Configuration;
using HotelBookingAPI.Data;
using HotelBookingAPI.Middleware;
using HotelBookingAPI.Models;
using HotelBookingAPI.Repositories;
using HotelBookingAPI.Services;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
EnvironmentFileLoader.Load();

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    connectionString = Environment.GetEnvironmentVariable("DATABASE_URL");
}

var jwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || Encoding.UTF8.GetByteCount(jwtKey) < 32)
{
    throw new InvalidOperationException("Jwt:Key phải được cấu hình với ít nhất 32 byte.");
}
if (string.IsNullOrWhiteSpace(builder.Configuration["Jwt:Issuer"]) ||
    string.IsNullOrWhiteSpace(builder.Configuration["Jwt:Audience"]))
{
    throw new InvalidOperationException("Jwt:Issuer và Jwt:Audience phải được cấu hình.");
}
if (!int.TryParse(builder.Configuration["Jwt:ExpireMinutes"], out var accessTokenMinutes) || accessTokenMinutes <= 0)
{
    throw new InvalidOperationException("Jwt:ExpireMinutes phải là số phút dương.");
}
if (!int.TryParse(builder.Configuration["Jwt:RefreshExpireDays"], out var refreshTokenDays) || refreshTokenDays <= 0)
{
    throw new InvalidOperationException("Jwt:RefreshExpireDays phải là số ngày dương.");
}

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
foreach (var origin in allowedOrigins)
{
    if (!Uri.TryCreate(origin, UriKind.Absolute, out var parsedOrigin) ||
        (parsedOrigin.Scheme != Uri.UriSchemeHttp && parsedOrigin.Scheme != Uri.UriSchemeHttps) ||
        parsedOrigin.AbsolutePath != "/" || !string.IsNullOrEmpty(parsedOrigin.Query) ||
        !string.IsNullOrEmpty(parsedOrigin.Fragment))
    {
        throw new InvalidOperationException("Mỗi giá trị Cors:AllowedOrigins phải là một origin HTTP(S) hợp lệ.");
    }
}

if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("Connection string 'DefaultConnection' or DATABASE_URL is not configured.");
}

// DbContext
builder.Services.AddDbContext<HotelDbContext>(options =>
    options.UseNpgsql(connectionString));

// Dependency Injection: interface -> lớp cài đặt
builder.Services.AddScoped<IRoomTypeRepository, RoomTypeRepository>();
builder.Services.AddScoped<IRoomTypeService, RoomTypeService>();
builder.Services.AddScoped<IRoomRepository, RoomRepository>();
builder.Services.AddScoped<IRoomService, RoomService>();
builder.Services.AddScoped<IAmenityRepository, AmenityRepository>();
builder.Services.AddScoped<AmenityService>();
builder.Services.AddScoped<ICustomerRepository, CustomerRepository>();
builder.Services.AddScoped<ICustomerService, CustomerService>();
builder.Services.AddScoped<IBookingRepository, BookingRepository>();
builder.Services.AddScoped<IBookingService, BookingService>();
builder.Services.AddScoped<IStatisticsRepository, StatisticsRepository>();
builder.Services.AddScoped<IStatisticsService, StatisticsService>();
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IRefreshSessionRepository, RefreshSessionRepository>();
builder.Services.AddScoped<IPaymentClaimRepository, PaymentClaimRepository>();
builder.Services.AddScoped<IPaymentClaimService, PaymentClaimService>();
builder.Services.AddScoped<AuditLogWriter>();
builder.Services.AddScoped<StaffService>();
builder.Services.AddScoped<IJwtTokenGenerator, JwtTokenGenerator>();
builder.Services.AddScoped<IAuthService, AuthService>();

// Controllers
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles;
    });

builder.Services.AddCors(options => options.AddPolicy("Frontend", policy =>
{
    if (allowedOrigins.Length > 0)
        policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod();
}));

// JWT Authentication
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!)),
            ClockSkew = TimeSpan.Zero
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var userIdValue = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                var sessionIdValue = context.Principal?.FindFirst("sessionId")?.Value;
                if (!int.TryParse(userIdValue, out var userId) ||
                    !int.TryParse(sessionIdValue, out var sessionId))
                {
                    context.Fail("Token session không hợp lệ.");
                    return;
                }

                var db = context.HttpContext.RequestServices.GetRequiredService<HotelDbContext>();
                var now = DateTime.UtcNow;
                var sessionIsActive = await db.RefreshSessions.AsNoTracking().AnyAsync(x =>
                    x.Id == sessionId &&
                    x.UserId == userId &&
                    x.RevokedAtUtc == null &&
                    x.ExpiresAtUtc > now);
                if (!sessionIsActive)
                    context.Fail("Phiên đăng nhập đã bị thu hồi hoặc hết hạn.");
            }
        };
    });

builder.Services.AddAuthorization();

// Swagger có nút Authorize để dán token
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Dán token vào ô bên dưới (không cần gõ chữ Bearer)"
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

// Chỉ bootstrap Admin từ secret được cấu hình, không tạo/reset thông tin mặc định.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<HotelDbContext>();
    var bootstrapUsername = Environment.GetEnvironmentVariable("BootstrapAdmin__Username");
    var bootstrapPassword = Environment.GetEnvironmentVariable("BootstrapAdmin__Password");

    if (string.IsNullOrWhiteSpace(bootstrapUsername) != string.IsNullOrWhiteSpace(bootstrapPassword))
    {
        throw new InvalidOperationException("Phải cấu hình đồng thời BootstrapAdmin__Username và BootstrapAdmin__Password.");
    }

    var adminExists = db.Users.Any(u => u.Role == "Admin");
    if (!adminExists && string.IsNullOrWhiteSpace(bootstrapUsername))
    {
        throw new InvalidOperationException("Chưa có Admin. Hãy cấu hình BootstrapAdmin__Username và BootstrapAdmin__Password bằng secret/environment.");
    }

    if (!string.IsNullOrWhiteSpace(bootstrapUsername))
    {
        var normalizedUsername = bootstrapUsername.Trim().ToLowerInvariant();
        if (!Regex.IsMatch(normalizedUsername, "^[a-z0-9._-]{3,50}$"))
            throw new InvalidOperationException("BootstrapAdmin__Username không hợp lệ.");
        AuthService.ValidatePassword(bootstrapPassword!, minimumLength: 12);

        if (!adminExists)
        {
            if (db.Users.Any(u => u.Username.ToLower() == normalizedUsername))
                throw new InvalidOperationException("BootstrapAdmin__Username đã được dùng bởi tài khoản hiện có.");

            db.Users.Add(new User
            {
                Username = normalizedUsername,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(bootstrapPassword!),
                Role = "Admin"
            });
            db.SaveChanges();
        }
    }
}

// Middleware bắt lỗi phải đặt đầu pipeline
app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseCors("Frontend");
app.UseAuthentication(); // phải đứng trước UseAuthorization
app.UseAuthorization();

app.MapControllers();

app.Run();
