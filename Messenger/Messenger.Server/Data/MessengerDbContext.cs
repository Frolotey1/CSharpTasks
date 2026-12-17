using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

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
        modelBuilder.Entity<User>(e => {
            e.HasKey(u => u.Id);
            e.Property(u => u.UserName).HasMaxLength(32).IsRequired();
            e.HasIndex(u => u.UserName).IsUnique();
            e.Property(u => u.PasswordHash).IsRequired();
            e.Property(u => u.PasswordSalt).IsRequired();
        });

        modelBuilder.Entity<Message>(e => {
            e.HasKey(m => m.Id);
            e.Property(m => m.Text).HasMaxLength(2000).IsRequired();

            e.HasOne(m => m.Sender).
              WithMany(u => u.SentMessages).
              HasForeignKey(m => m.SenderId).
              OnDelete(DeleteBehavior.Cascade);

            e.HasOne(m => m.Recipient).
              WithMany(u => u.ReceivedMessages).
              HasForeignKey(m => m.RecipientId).
              OnDelete(DeleteBehavior.Restrict);
        });
    }
}
