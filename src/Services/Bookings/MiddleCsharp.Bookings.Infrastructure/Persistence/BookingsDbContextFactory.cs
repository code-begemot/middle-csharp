using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MiddleCsharp.Bookings.Infrastructure.Persistence;

internal sealed class BookingsDbContextFactory : IDesignTimeDbContextFactory<BookingsDbContext>
{
    private const string DefaultConnectionString =
        "Host=localhost;Port=5435;Database=bookingsdb;Username=postgres;Password=postgres";

    public BookingsDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? DefaultConnectionString;

        var options = new DbContextOptionsBuilder<BookingsDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new BookingsDbContext(options);
    }
}
