using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Moderation.Domain.Copyright;
using Memorial.Api.Shared.Api;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Memorial.Api.Modules.Moderation.Application.Copyright;

public sealed record CopyrightCommandContext(
    MemorialDbContext Db,
    CopyrightCase Case,
    Guid StaffUserId,
    DateTimeOffset UtcNow);

public sealed record CopyrightCommandOutcome(int? ErrorStatus = null, string? ErrorCode = null, string? ErrorDetail = null)
{
    public bool Success => ErrorStatus is null;
    public static CopyrightCommandOutcome Ok() => new();
    public static CopyrightCommandOutcome Error(int status, string code, string detail) => new(status, code, detail);
}

public sealed class CopyrightCommandExecutor(MemorialDbContext db, CopyrightProjection projection)
{
    public async Task<IActionResult> ExecuteAsync<TRequest>(
        Guid caseId,
        string commandName,
        TRequest request,
        int expectedVersion,
        string? idempotencyKey,
        Guid staffUserId,
        Func<CopyrightCommandContext, CancellationToken, Task<CopyrightCommandOutcome>> operation,
        CancellationToken ct)
    {
        var key = idempotencyKey?.Trim();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 200)
            return ApiProblem.Create(400, "idempotency_key_required", "Заголовок Idempotency-Key обязателен и не должен превышать 200 символов.");
        var requestJson = JsonSerializer.Serialize(request, CopyrightJson.Options);
        var requestHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(requestJson))).ToLowerInvariant();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var previous = await db.Set<StaffCommandRecord>().SingleOrDefaultAsync(
            x => x.UserId == staffUserId && x.IdempotencyKey == key, ct);
        if (previous is not null)
        {
            if (previous.CaseId != caseId || previous.RequestHash != requestHash)
                return ApiProblem.Create(409, "idempotency_payload_mismatch", "Idempotency-Key уже использован с другим содержимым команды.");
            var cached = JsonSerializer.Deserialize<CopyrightCaseStaffDto>(previous.ResponseJson, CopyrightJson.Options);
            return new OkObjectResult(cached);
        }

        var item = await db.Set<CopyrightCase>().SingleOrDefaultAsync(x => x.Id == caseId, ct);
        if (item is null) return ApiProblem.Create(404, "case_not_found", "Дело не найдено.");
        if (item.Version != expectedVersion)
            return ApiProblem.Create(409, "version_conflict", "Версия дела изменилась. Обновите данные и повторите команду.");

        var now = DateTimeOffset.UtcNow;
        var outcome = await operation(new CopyrightCommandContext(db, item, staffUserId, now), ct);
        if (!outcome.Success)
        {
            await transaction.RollbackAsync(ct);
            return ApiProblem.Create(outcome.ErrorStatus!.Value, outcome.ErrorCode!, "Команда не выполнена.", outcome.ErrorDetail);
        }

        item.Version++;
        item.UpdatedAt = now;
        await db.SaveChangesAsync(ct);
        var dto = await projection.StaffAsync(caseId, ct);
        var responseJson = JsonSerializer.Serialize(dto, CopyrightJson.Options);
        db.Add(new StaffCommandRecord
        {
            Id = Guid.NewGuid(),
            UserId = staffUserId,
            IdempotencyKey = key,
            CaseId = caseId,
            CommandName = commandName,
            RequestHash = requestHash,
            ResponseJson = responseJson,
            CreatedAt = now
        });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return new OkObjectResult(dto);
    }
}
