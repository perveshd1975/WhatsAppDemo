using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace WhatsAppDemo.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<Message> Messages => Set<Message>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Conversation>().HasIndex(c => c.Phone).IsUnique();
        model.Entity<Conversation>().HasIndex(c => c.UserId).IsUnique();
        model.Entity<Conversation>().Ignore(c => c.ReplyWindowEndsAt);

        // Unique, so a webhook that Meta delivers twice cannot create a duplicate message.
        model.Entity<Message>().HasIndex(m => m.WhatsAppId).IsUnique();
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder config) =>
        config.Properties<DateTime>().HaveConversion<UtcConverter>();

    // SQLite does not store the time zone, so mark values as UTC when reading them back.
    private class UtcConverter() : ValueConverter<DateTime, DateTime>(
        v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
}
