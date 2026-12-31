using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Moderation.Domain;
using Memorial.Api.Shared.Email;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Moderation.Application;

public interface INotificationOutboxWriter
{
    Task<bool> EnqueueAsync(
        MemorialDbContext db,
        string recipientEmail,
        string subject,
        string plainTextBody,
        string templateKind,
        string idempotencyKey,
        DateTimeOffset utcNow,
        TimeSpan? delay = null,
        CancellationToken ct = default);
}

public interface INotificationOutboxProcessor
{
    Task<int> ProcessPendingAsync(int batchSize = 20, CancellationToken ct = default);
}

public sealed class NotificationOutboxWriter : INotificationOutboxWriter
{
    public async Task<bool> EnqueueAsync(
        MemorialDbContext db,
        string recipientEmail,
        string subject,
        string plainTextBody,
        string templateKind,
        string idempotencyKey,
        DateTimeOffset utcNow,
        TimeSpan? delay = null,
        CancellationToken ct = default)
    {
        var email = recipientEmail?.Trim() ?? string.Empty;
        if (email.Length == 0) throw new ArgumentException("Recipient email is required.", nameof(recipientEmail));
        if (string.IsNullOrWhiteSpace(subject)) throw new ArgumentException("Subject is required.", nameof(subject));
        if (string.IsNullOrWhiteSpace(templateKind))
            throw new ArgumentException("Template kind is required.", nameof(templateKind));
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            throw new ArgumentException("Idempotency key is required.", nameof(idempotencyKey));
        if (idempotencyKey.Length > 500)
            throw new ArgumentException("Idempotency key is too long.", nameof(idempotencyKey));
        if (db.Set<NotificationOutboxMessage>().Local.Any(item => item.IdempotencyKey == idempotencyKey) ||
            await db.Set<NotificationOutboxMessage>().AnyAsync(item => item.IdempotencyKey == idempotencyKey, ct))
            return false;

        utcNow = utcNow.ToUniversalTime();
        db.Add(new NotificationOutboxMessage
        {
            Id = Guid.NewGuid(),
            RecipientEmail = email,
            Subject = subject.Trim(),
            PlainTextBody = plainTextBody ?? string.Empty,
            TemplateKind = templateKind.Trim(),
            IdempotencyKey = idempotencyKey,
            CreatedAt = utcNow,
            SendAfter = utcNow + (delay ?? TimeSpan.Zero)
        });
        return true;
    }
}

public sealed class NotificationOutboxProcessor(
    MemorialDbContext db,
    IEmailSender emailSender) : INotificationOutboxProcessor
{
    public async Task<int> ProcessPendingAsync(int batchSize = 20, CancellationToken ct = default)
    {
        if (batchSize <= 0) return 0;
        var now = DateTimeOffset.UtcNow;
        var messages = await db.Set<NotificationOutboxMessage>()
            .Where(item => item.SentAt == null && item.SendAfter <= now && item.AttemptCount < 10)
            .OrderBy(item => item.CreatedAt).ThenBy(item => item.Id).Take(batchSize).ToListAsync(ct);
        var sent = 0;
        foreach (var message in messages)
        {
            try
            {
                await emailSender.SendAsync(message.RecipientEmail, message.Subject, message.PlainTextBody, ct);
                message.SentAt = DateTimeOffset.UtcNow;
                message.LastError = null;
                sent++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                message.AttemptCount++;
                message.LastError = exception.GetType().Name;
            }

            await db.SaveChangesAsync(ct);
        }

        return sent;
    }
}
