using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Reading.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Memorial.Api.Modules.Reading.Infrastructure;

public sealed class UserWorkAccessConfiguration : IEntityTypeConfiguration<UserWorkAccess>
{
    public void Configure(EntityTypeBuilder<UserWorkAccess> builder)
    {
        builder.HasKey(access => access.Id);
        builder.HasOne(access => access.Work).WithMany().HasForeignKey(access => access.WorkId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(access => new { access.UserId, access.WorkId }).IsUnique();
        builder.Property(access => access.Source).HasMaxLength(100).IsRequired();
    }
}

public sealed class DeliveryTokenRecordConfiguration : IEntityTypeConfiguration<DeliveryTokenRecord>
{
    public void Configure(EntityTypeBuilder<DeliveryTokenRecord> builder)
    {
        builder.HasKey(token => token.Id);
        builder.Property(token => token.TokenHash).HasMaxLength(64).IsRequired();
        builder.HasIndex(token => token.TokenHash).IsUnique();
        builder.Property(token => token.SessionId).HasMaxLength(128);
        builder.HasOne(token => token.Work).WithMany().HasForeignKey(token => token.WorkId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(token => token.WorkPart).WithMany().HasForeignKey(token => token.WorkPartId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(token => token.WorkVersion).WithMany().HasForeignKey(token => token.WorkVersionId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(token => new { token.UserId, token.ExpiresAt });
    }
}

public sealed class UserReadingPositionConfiguration : IEntityTypeConfiguration<UserReadingPosition>
{
    public void Configure(EntityTypeBuilder<UserReadingPosition> builder)
    {
        builder.HasKey(position => new { position.UserId, position.WorkId });
        ReadingConfiguration.ConfigureLocator(builder);
        builder.HasOne(position => position.Work).WithMany().HasForeignKey(position => position.WorkId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(position => position.WorkPart).WithMany().HasForeignKey(position => position.WorkPartId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(position => position.WorkVersion).WithMany().HasForeignKey(position => position.WorkVersionId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(position => new { position.UserId, position.ServerUpdatedAt });
    }
}

public sealed class ReadingPositionDeviceStateConfiguration : IEntityTypeConfiguration<ReadingPositionDeviceState>
{
    public void Configure(EntityTypeBuilder<ReadingPositionDeviceState> builder)
    {
        builder.HasKey(state => new { state.UserId, state.WorkId, state.DeviceId });
        ReadingConfiguration.ConfigureLocator(builder);
        builder.HasOne(state => state.Work).WithMany().HasForeignKey(state => state.WorkId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<WorkPart>().WithMany().HasForeignKey(state => state.WorkPartId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<WorkVersion>().WithMany().HasForeignKey(state => state.WorkVersionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PositionSyncCommandConfiguration : IEntityTypeConfiguration<PositionSyncCommand>
{
    public void Configure(EntityTypeBuilder<PositionSyncCommand> builder)
    {
        builder.HasKey(command => new { command.UserId, command.CommandId });
        builder.HasOne<Work>().WithMany().HasForeignKey(command => command.WorkId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(command => new { command.UserId, command.WorkId, command.ProcessedAt });
    }
}

public sealed class LibraryEntryConfiguration : IEntityTypeConfiguration<LibraryEntry>
{
    public void Configure(EntityTypeBuilder<LibraryEntry> builder)
    {
        builder.HasKey(entry => entry.Id);
        builder.HasOne(entry => entry.Work).WithMany().HasForeignKey(entry => entry.WorkId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(entry => new { entry.UserId, entry.WorkId }).IsUnique();
        builder.HasIndex(entry => new { entry.UserId, entry.UpdatedAt });
        builder.Property(entry => entry.Shelf)
            .HasConversion(value => value.ToString().ToLowerInvariant(),
                value => Enum.Parse<LibraryShelf>(value, true))
            .HasMaxLength(16);
    }
}

public sealed class ReadingHistoryEntryConfiguration : IEntityTypeConfiguration<ReadingHistoryEntry>
{
    public void Configure(EntityTypeBuilder<ReadingHistoryEntry> builder)
    {
        builder.HasKey(entry => new { entry.UserId, entry.WorkId, entry.WorkPartId });
        builder.HasOne(entry => entry.Work).WithMany().HasForeignKey(entry => entry.WorkId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(entry => entry.WorkPart).WithMany().HasForeignKey(entry => entry.WorkPartId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(entry => new { entry.UserId, entry.LastReadAt });
    }
}

public sealed class AuthorSubscriptionConfiguration : IEntityTypeConfiguration<AuthorSubscription>
{
    public void Configure(EntityTypeBuilder<AuthorSubscription> builder)
    {
        builder.HasKey(subscription => new { subscription.UserId, subscription.AuthorId });
        builder.HasOne(subscription => subscription.Author).WithMany().HasForeignKey(subscription => subscription.AuthorId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(subscription => subscription.AuthorId);
    }
}

public sealed class NotificationItemConfiguration : IEntityTypeConfiguration<NotificationItem>
{
    public void Configure(EntityTypeBuilder<NotificationItem> builder)
    {
        builder.HasKey(notification => notification.Id);
        builder.HasOne(notification => notification.Work).WithMany().HasForeignKey(notification => notification.WorkId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(notification => notification.Type).HasMaxLength(32).IsRequired();
        builder.Property(notification => notification.Title).HasMaxLength(300).IsRequired();
        builder.Property(notification => notification.Body).HasMaxLength(1000).IsRequired();
        builder.Property(notification => notification.Url).HasMaxLength(1000).IsRequired();
        builder.Property(notification => notification.DedupKey).HasMaxLength(500).IsRequired();
        builder.HasIndex(notification => new { notification.UserId, notification.DedupKey }).IsUnique();
        builder.HasIndex(notification => new { notification.UserId, notification.CreatedAt });
    }
}

public sealed class UserBlockVisitConfiguration : IEntityTypeConfiguration<UserBlockVisit>
{
    public void Configure(EntityTypeBuilder<UserBlockVisit> builder)
    {
        builder.HasKey(visit => new { visit.UserId, visit.WorkPartId, visit.BlockId });
        builder.HasOne(visit => visit.WorkPart).WithMany().HasForeignKey(visit => visit.WorkPartId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(visit => visit.BlockId).HasMaxLength(400).IsRequired();
    }
}

public sealed class UserPartProgressConfiguration : IEntityTypeConfiguration<UserPartProgress>
{
    public void Configure(EntityTypeBuilder<UserPartProgress> builder)
    {
        builder.HasKey(progress => new { progress.UserId, progress.WorkPartId });
        builder.HasOne(progress => progress.WorkPart).WithMany().HasForeignKey(progress => progress.WorkPartId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(progress => new { progress.UserId, progress.CompletedAt });
    }
}

public sealed class UserWorkCompletionConfiguration : IEntityTypeConfiguration<UserWorkCompletion>
{
    public void Configure(EntityTypeBuilder<UserWorkCompletion> builder)
    {
        builder.HasKey(completion => new { completion.UserId, completion.WorkId });
        builder.HasOne(completion => completion.Work).WithMany().HasForeignKey(completion => completion.WorkId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Property(completion => completion.WorkType).HasMaxLength(32).IsRequired();
        builder.HasIndex(completion => new { completion.UserId, completion.CompletedAt });
    }
}

public sealed class ActiveReadingIntervalConfiguration : IEntityTypeConfiguration<ActiveReadingInterval>
{
    public void Configure(EntityTypeBuilder<ActiveReadingInterval> builder)
    {
        builder.HasKey(interval => interval.Id);
        builder.HasIndex(interval => new { interval.UserId, interval.IntervalId }).IsUnique();
        builder.HasIndex(interval => new { interval.UserId, interval.UtcDate });
        builder.HasOne(interval => interval.Work).WithMany().HasForeignKey(interval => interval.WorkId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(interval => interval.WorkPart).WithMany().HasForeignKey(interval => interval.WorkPartId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class UserReadingTotalConfiguration : IEntityTypeConfiguration<UserReadingTotal>
{
    public void Configure(EntityTypeBuilder<UserReadingTotal> builder)
    {
        builder.HasKey(total => total.UserId);
    }
}

internal static class ReadingConfiguration
{
    public static void ConfigureLocator<T>(EntityTypeBuilder<T> builder) where T : class
    {
        builder.Property("BlockId").HasMaxLength(400).IsRequired();
        builder.Property("TextPrefix").HasMaxLength(120).IsRequired();
        builder.Property("TextSuffix").HasMaxLength(120).IsRequired();
        builder.Property("ReaderSettingsHash").HasMaxLength(64).IsRequired();
        builder.Property("DeviceId").HasMaxLength(64).IsRequired();
    }
}
