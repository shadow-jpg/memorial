using System.Collections.Concurrent;

namespace Memorial.Api.Shared.Email;

public sealed record CapturedEmail(string To, string Subject, string TextBody, DateTimeOffset SentAtUtc);

public interface ICapturedEmailStore
{
    IReadOnlyList<CapturedEmail> GetEmails(string? toEmail);
}

public sealed class CapturedEmailSink : IEmailSender, ICapturedEmailStore
{
    private const int Capacity = 200;
    private readonly ConcurrentQueue<CapturedEmail> _emails = new();

    public Task SendAsync(
        string toEmail,
        string subject,
        string plainTextBody,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _emails.Enqueue(new CapturedEmail(toEmail, subject, plainTextBody, DateTimeOffset.UtcNow));
        while (_emails.Count > Capacity && _emails.TryDequeue(out _))
        {
        }

        return Task.CompletedTask;
    }

    public IReadOnlyList<CapturedEmail> GetEmails(string? toEmail)
    {
        return _emails
            .Where(email => toEmail is null || string.Equals(email.To, toEmail, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(email => email.SentAtUtc)
            .ToArray();
    }
}
