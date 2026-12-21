using GameSphere_backend.Models.BackendModels;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Data;

/// <summary>
/// Session with the GameSphere database.
/// </summary>
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users { get; set; }
}
