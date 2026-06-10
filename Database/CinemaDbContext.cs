using Microsoft.EntityFrameworkCore;
using CinemaBookingApi.Models;

namespace CinemaBookingApi.Database;

public class CinemaDbContext : DbContext
{
    public CinemaDbContext(DbContextOptions<CinemaDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<MovieShow> MovieShows => Set<MovieShow>();
    public DbSet<Booking> Bookings => Set<Booking>();
}