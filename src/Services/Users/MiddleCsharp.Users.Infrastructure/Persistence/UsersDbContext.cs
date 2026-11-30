using Microsoft.EntityFrameworkCore;
using MiddleCsharp.Users.Domain.Entities;

namespace MiddleCsharp.Users.Infrastructure.Persistence;

internal sealed class UsersDbContext : DbContext
{
    public UsersDbContext(DbContextOptions<UsersDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(UsersDbContext).Assembly);
    }
}
