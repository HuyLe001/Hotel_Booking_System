using HotelBookingAPI.Common;
using HotelBookingAPI.DTOs;
using HotelBookingAPI.Models;
using HotelBookingAPI.Repositories;

namespace HotelBookingAPI.Services;

public class BookingService : IBookingService
{
    private readonly IBookingRepository _repo;
    private readonly AuditLogWriter _audit;

    public BookingService(IBookingRepository repo, AuditLogWriter audit)
    {
        _repo = repo;
        _audit = audit;
    }

    public async Task<List<BookingDto>> GetAllAsync(BookingFilter filter, CurrentUser user)
    {
        if (!user.IsOperator)
        {
            if (user.CustomerId == null)
                throw new UnauthorizedAccessException(NoPermission);

            filter.CustomerId = user.CustomerId;
        }

        if (filter.From.HasValue)
            filter.From = AsBookingDate(filter.From.Value);
        if (filter.To.HasValue)
            filter.To = AsBookingDate(filter.To.Value);
        if (filter.From.HasValue && filter.To.HasValue && filter.From.Value > filter.To.Value)
            throw new ArgumentException("Ngày bắt đầu phải trước hoặc bằng ngày kết thúc");

        var items = await _repo.GetAllAsync(filter);
        return items.Select(ToDto).ToList();
    }

    public async Task<BookingDto> GetByIdAsync(int id, CurrentUser user)
    {
        var booking = await _repo.GetByIdAsync(id)
            ?? throw new KeyNotFoundException($"Không tìm thấy booking có Id = {id}");

        EnsureCanAccess(booking.CustomerId, user);
        return ToDto(booking);
    }

    public async Task<List<RoomDto>> GetAvailableRoomsAsync(DateTime checkIn, DateTime checkOut, int? roomTypeId)
    {
        if (checkOut.Date <= checkIn.Date)
            throw new ArgumentException("Ngày trả phòng phải sau ngày nhận phòng");

        var rooms = await _repo.GetAvailableRoomsAsync(AsBookingDate(checkIn), AsBookingDate(checkOut), roomTypeId);
        return rooms.Select(ToRoomDto).ToList();
    }

    public async Task<BookingDto> CreateAsync(CreateBookingDto dto, CurrentUser user)
    {
        var customerId = user.IsOperator ? dto.CustomerId : user.CustomerId;
        if (customerId == null)
            throw new UnauthorizedAccessException(NoPermission);

        var checkIn = AsBookingDate(dto.CheckInDate);
        var checkOut = AsBookingDate(dto.CheckOutDate);

        ValidateDates(checkIn, checkOut);

        if (!await _repo.CustomerExistsAsync(customerId.Value))
            throw new ArgumentException("Khách hàng không tồn tại");

        var room = await _repo.GetRoomWithTypeAsync(dto.RoomId)
            ?? throw new ArgumentException("Phòng không tồn tại");

        if (room.Status != "Available")
            throw new ArgumentException("Phòng đang bảo trì, không thể đặt");

        var booking = new Booking
        {
            CustomerId = customerId.Value,
            RoomId = dto.RoomId,
            CheckInDate = checkIn,
            CheckOutDate = checkOut,
            TotalPrice = CalculatePrice(checkIn, checkOut, room.RoomType!.PricePerNight),
            Status = BookingStatus.Pending
        };

        if (!await _repo.AddIfAvailableAsync(booking))
            throw new ArgumentException("Phòng đã có người đặt trong khoảng thời gian này");

        _audit.Record(user.UserId, user.IsAdmin ? "Admin" : user.IsStaff ? "Staff" : "Customer",
            "Booking.Created", "Booking", booking.Id.ToString());
        await _repo.SaveChangesAsync();

        var saved = await _repo.GetByIdAsync(booking.Id);
        return ToDto(saved!);
    }

    public async Task UpdateDatesAsync(int id, UpdateBookingDatesDto dto, CurrentUser user)
    {
        var booking = await _repo.GetForUpdateWithRoomAsync(id)
            ?? throw new KeyNotFoundException($"Không tìm thấy booking có Id = {id}");

        EnsureCanAccess(booking.CustomerId, user);

        if (booking.Status != BookingStatus.Pending)
            throw new ArgumentException("Chỉ được đổi ngày khi booking đang ở trạng thái Pending");

        var checkIn = AsBookingDate(dto.CheckInDate);
        var checkOut = AsBookingDate(dto.CheckOutDate);

        ValidateDates(checkIn, checkOut);
        var price = CalculatePrice(checkIn, checkOut, booking.Room!.RoomType!.PricePerNight);
        if (!await _repo.UpdateDatesIfAvailableAsync(booking, checkIn, checkOut, price))
            throw new ArgumentException("Phòng đã có người đặt trong khoảng thời gian này");

        RecordAudit(user, "Booking.DatesUpdated", id);
        await _repo.SaveChangesAsync();
    }

    public async Task ConfirmAsync(int id, CurrentUser user)
    {
        if (!user.IsOperator)
            throw new UnauthorizedAccessException(NoPermission);

        var booking = await _repo.GetForUpdateAsync(id)
            ?? throw new KeyNotFoundException($"Không tìm thấy booking có Id = {id}");

        if (booking.Status != BookingStatus.Pending)
            throw new ArgumentException("Chỉ xác nhận được booking đang ở trạng thái Pending");

        booking.Status = BookingStatus.Confirmed;
        RecordAudit(user, "Booking.Confirmed", id);
        await _repo.SaveChangesAsync();
    }

    public async Task CancelAsync(int id, CurrentUser user)
    {
        var booking = await _repo.GetForUpdateAsync(id)
            ?? throw new KeyNotFoundException($"Không tìm thấy booking có Id = {id}");

        EnsureCanAccess(booking.CustomerId, user);

        if (booking.Status == BookingStatus.Cancelled)
            throw new ArgumentException("Booking đã được hủy trước đó");

        if (booking.CheckInDate.Date <= DateTime.Today && booking.Status == BookingStatus.Confirmed)
            throw new ArgumentException("Không thể hủy booking đã đến ngày nhận phòng");

        booking.Status = BookingStatus.Cancelled;
        RecordAudit(user, "Booking.Cancelled", id);
        await _repo.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id, CurrentUser user)
    {
        if (!user.IsAdmin)
            throw new UnauthorizedAccessException(NoPermission);

        var booking = await _repo.GetForUpdateAsync(id)
            ?? throw new KeyNotFoundException($"Không tìm thấy booking có Id = {id}");

        if (booking.Status != BookingStatus.Cancelled)
            throw new ArgumentException("Chỉ được xóa booking đã hủy");
        if (await _repo.HasPaymentClaimsAsync(id))
            throw new ArgumentException("Không thể xóa booking đã có yêu cầu thanh toán");

        _repo.Remove(booking);
        RecordAudit(user, "Booking.Deleted", id);
        await _repo.SaveChangesAsync();
    }

    private const string NoPermission = "Bạn không có quyền thực hiện thao tác này";

    private void RecordAudit(CurrentUser user, string action, int bookingId) =>
        _audit.Record(user.UserId, user.IsAdmin ? "Admin" : user.IsStaff ? "Staff" : "Customer",
            action, "Booking", bookingId.ToString());

    private static void EnsureCanAccess(int bookingCustomerId, CurrentUser user)
    {
        if (!user.IsOperator && user.CustomerId != bookingCustomerId)
            throw new UnauthorizedAccessException(NoPermission);
    }

    private static void ValidateDates(DateTime checkIn, DateTime checkOut)
    {
        if (checkIn < DateTime.Today)
            throw new ArgumentException("Ngày nhận phòng không được nằm trong quá khứ");

        if (checkOut <= checkIn)
            throw new ArgumentException("Ngày trả phòng phải sau ngày nhận phòng");
    }

    private static decimal CalculatePrice(DateTime checkIn, DateTime checkOut, decimal pricePerNight) =>
        (checkOut - checkIn).Days * pricePerNight;

    private static DateTime AsBookingDate(DateTime value) =>
        DateTime.SpecifyKind(value.Date, DateTimeKind.Unspecified);

    private static BookingDto ToDto(Booking x) => new()
    {
        Id = x.Id,
        CustomerId = x.CustomerId,
        CustomerName = x.Customer?.FullName ?? string.Empty,
        RoomId = x.RoomId,
        RoomNumber = x.Room?.RoomNumber ?? string.Empty,
        RoomTypeName = x.Room?.RoomType?.Name ?? string.Empty,
        CheckInDate = x.CheckInDate,
        CheckOutDate = x.CheckOutDate,
        TotalPrice = x.TotalPrice,
        Status = x.Status.ToString()
    };

    private static RoomDto ToRoomDto(Room x) => new()
    {
        Id = x.Id,
        RoomNumber = x.RoomNumber,
        Status = x.Status,
        RoomTypeId = x.RoomTypeId,
        RoomTypeName = x.RoomType?.Name ?? string.Empty,
        PricePerNight = x.RoomType?.PricePerNight ?? 0,
        Amenities = x.Amenities.Select(a => a.Name).ToList()
    };
}