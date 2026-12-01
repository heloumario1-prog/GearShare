using GearShare.Admin.Data;
using GearShare.Admin.Models;
using Microsoft.EntityFrameworkCore;
namespace GearShare.Admin.Repositories;
public interface IReportingRepository
{
    IQueryable<Reservation> Reservations { get; }
    IQueryable<BookingPaymentRecord> Payments { get; }
    IQueryable<RentalItem> RentalItems { get; }
}
public sealed class ReportingRepository(ApplicationDbContext db) : IReportingRepository
{
    public IQueryable<Reservation> Reservations => db.Reservations.AsNoTracking();
    public IQueryable<BookingPaymentRecord> Payments => db.BookingPaymentRecords.AsNoTracking();
    public IQueryable<RentalItem> RentalItems => db.RentalItems.AsNoTracking();
}
