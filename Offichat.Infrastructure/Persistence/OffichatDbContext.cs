using Microsoft.EntityFrameworkCore;
using Offichat.Application.Accounts;
using Offichat.Domain.Entities;

namespace Offichat.Infrastructure.Persistence;

public class OffichatDbContext(DbContextOptions<OffichatDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Player> Players => Set<Player>();
    public DbSet<ChatLog> ChatLogs => Set<ChatLog>();
    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Role>(role =>
        {
            role.Property(r => r.Name).HasMaxLength(50);
            role.HasData(
                new Role { Id = Role.AdminId, Name = "Admin" },
                new Role { Id = Role.UserId, Name = "User" });
        });

        modelBuilder.Entity<User>(user =>
        {
            // Wider than AccountRules allows, because accounts from the first version may be longer.
            user.Property(u => u.Username).HasMaxLength(50);
            user.HasIndex(u => u.Username).IsUnique();
        });

        modelBuilder.Entity<Player>(player =>
        {
            player.Property(p => p.DisplayName).HasMaxLength(AccountRules.DisplayNameMaxLength);
            player.Property(p => p.JobTitle).HasMaxLength(AccountRules.JobTitleMaxLength);
            player.Property(p => p.StatusMessage).HasMaxLength(AccountRules.StatusMessageMaxLength);
            player.Property(p => p.AppearanceData).HasColumnType("jsonb");
        });

        modelBuilder.Entity<ChatLog>(log =>
        {
            log.Property(l => l.Type).HasMaxLength(20);
            log.HasIndex(l => new { l.Type, l.Id });
        });

        modelBuilder.Entity<AuthSession>(session =>
        {
            session.Property(s => s.TokenHash).HasMaxLength(32);
            session.HasIndex(s => s.TokenHash).IsUnique();
        });
    }
}
