using AutoMapper;
using NoName_Hotel.Application.DTO.BookingsDto;
using NoName_Hotel.Domain.Entities.Models;
namespace NoName_Hotel.Application.Mappers;
public class BookingMappingProfile : Profile
{
    public BookingMappingProfile()
    {
        CreateMap<Booking, GetBookingDto>()
            .ForCtorParam("HotelName", o => o.MapFrom(s => s.Hotel != null ? s.Hotel.Name : string.Empty))
            .ForCtorParam("RoomIds", o => o.MapFrom(s => s.RoomReservations.Select(a => a.RoomId).ToArray()))
            .ForCtorParam("CurrencyCode", o => o.MapFrom(s => s.Hotel != null ? s.Hotel.CurrencyCode : "NGN"))
            .ForCtorParam("Guests", o => o.MapFrom(s => s.Guest))
            .ForCtorParam("Status", o => o.MapFrom(s => s.Status.ToString()))
            .ForMember(d => d.Adults, o => o.MapFrom(s => s.Rooms > 0 && s.RoomReservations.Count == s.Rooms && s.RoomReservations.All(r => r.Adults.HasValue) ? s.RoomReservations.Sum(r => r.Adults) : null))
            .ForMember(d => d.Children, o => o.MapFrom(s => s.Rooms > 0 && s.RoomReservations.Count == s.Rooms && s.RoomReservations.All(r => r.Children.HasValue) ? s.RoomReservations.Sum(r => r.Children) : null))
            .ForMember(d => d.IsCheckedIn, o => o.MapFrom(s => s.ActualCheckInAt.HasValue && !s.ActualCheckOutAt.HasValue))
            .ForMember(d => d.IsCheckedOut, o => o.MapFrom(s => s.ActualCheckOutAt.HasValue))
            .ForMember(d => d.TimeZoneId, o => o.MapFrom(s => s.Hotel != null ? s.Hotel.TimeZoneId : "Africa/Lagos"));
        CreateMap<CreateBookingDto, Booking>(MemberList.Source)
            .ForMember(d => d.Guest, o => o.MapFrom(s => s.Guests))
            .ForSourceMember(s => s.RequestId, o => o.DoNotValidate())
            .ForSourceMember(s => s.ExpectedTotal, o => o.DoNotValidate())
            .ForSourceMember(s => s.Adults, o => o.DoNotValidate())
            .ForSourceMember(s => s.Children, o => o.DoNotValidate())
            .ForSourceMember(s => s.RoomIds, o => o.DoNotValidate());
        CreateMap<UpdateBookingDto, Booking>(MemberList.Source)
            .ForMember(d => d.Guest, o => o.MapFrom(s => s.Guests))
            .ForMember(d => d.RowVersion, o => o.Ignore())
            .ForSourceMember(s => s.RowVersion, o => o.DoNotValidate())
            .ForSourceMember(s => s.Adults, o => o.DoNotValidate())
            .ForSourceMember(s => s.Children, o => o.DoNotValidate())
            .ForSourceMember(s => s.RoomIds, o => o.DoNotValidate());
    }
}
