using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Messenger.Server.Data;

public class MessengerDbContext : DbContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Message> Messages => Set<Message>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.UseSqlite("Data Source=Messenger.db");
        optionsBuilder.LogTo(Console.WriteLine,LogLevel.Warning);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(e => 
        {
            e.HasKey(u => u.Id);
            e.Property(u => u.UserName).HasMaxLength(32).IsRequired();
            e.HasIndex(u => u.UserName).IsUnique();
            e.Property(u => u.PasswordHash).IsRequired();
            e.Property(u => u.PasswordSalt).IsRequired();
            e.Property(u => u.LastSeenAt).IsRequired();
        });

        modelBuilder.Entity<Message>(e =>
        {
            e.HasKey(m => m.Id);
            e.Property(m => m.Body).HasMaxLength(2000).IsRequired();

            e.HasOne(m => m.Sender).
              WithMany(u => u.SentMessages).
              HasForeignKey(m => m.SenderId).
              OnDelete(DeleteBehavior.Cascade);

            e.HasOne(m => m.Recipient).
              WithMany(u => u.ReceivedMessages).
              HasForeignKey(m => m.RecipientId).
              OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Session>(e =>
        {
            e.HasKey(s => s.Id);
            e.Property(s => s.Token).HasMaxLength(64).IsRequired();
            e.HasIndex(s => s.Token).IsUnique();
            e.Property(s => s.UserId).IsRequired();
            e.HasOne(s => s.User).
              WithMany(u => u.Sessions).
              HasForeignKey(s => s.UserId).
              OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<User>().HasData(new User
        {
            Id = 1000,
            UserName = "Test",
            PasswordHash = "!",
            PasswordSalt = "!",
            CreatedAt = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            LastSeenAt = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc)
        });
    }
}
