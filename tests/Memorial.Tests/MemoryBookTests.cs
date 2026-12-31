using System.Net;
using System.Text.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Archive.Domain;
using Memorial.Api.Modules.Identity.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class MemoryBookTests(MediaApiFactory factory) : IClassFixture<MediaApiFactory>
{
    [Fact]
    public async Task GuestGets401AndUnconfirmedUserGets403()
    {
        using var guest = ApiClient.Create(factory);
        using var guestResponse = await guest.PostAsJsonAsync("/api/v1/memorial/memory-book",
            new { text = "Достаточно длинная запись памяти" });
        Assert.Equal(HttpStatusCode.Unauthorized, guestResponse.StatusCode);
        using var unconfirmed = await D1TestHelper.CreateUserAsync(factory, confirmed: false);
        using var forbidden = await unconfirmed.Client.PostAsJsonAsync("/api/v1/memorial/memory-book",
            new { text = "Достаточно длинная запись памяти" });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task InvalidTextReturns400WithStableCode()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var response = await author.Client.PostAsJsonAsync("/api/v1/memorial/memory-book", new { text = "abc" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_memory_book_text", await D1TestHelper.ProblemCodeAsync(response));
    }

    [Fact]
    public async Task SubmissionIsPremoderatedThenApproveReturnAndRejectChangeVisibility()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var text = $"Запись премодерации {Guid.NewGuid():N}";
        using var submitted = await author.Client.PostAsJsonAsync("/api/v1/memorial/memory-book", new { text });
        Assert.Equal(HttpStatusCode.Accepted, submitted.StatusCode);
        var pendingJson = await submitted.Content.ReadAsStringAsync();
        Assert.Contains("pending", pendingJson);
        Assert.DoesNotContain(text, await author.Client.GetStringAsync("/api/v1/public/memorial/memory-book"));
        var id = await FindStaffIdAsync(moderator, text, "pending");
        using var approved = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/memory-book/{id}/approve", new { note = "Проверено" });
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        Assert.Contains(text, await author.Client.GetStringAsync("/api/v1/public/memorial/memory-book"));
        using var returned = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/memory-book/{id}/return-to-pending", new { });
        Assert.Equal(HttpStatusCode.OK, returned.StatusCode);
        Assert.DoesNotContain(text, await author.Client.GetStringAsync("/api/v1/public/memorial/memory-book"));
        Assert.Equal(id, await FindStaffIdAsync(moderator, text, "pending"));
        using var rejected = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/memory-book/{id}/reject", new { reason = "Не подходит для книги памяти" });
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        Assert.DoesNotContain(text, await author.Client.GetStringAsync("/api/v1/public/memorial/memory-book"));
        Assert.Equal(id, await FindStaffIdAsync(moderator, text, "rejected"));
    }

    [Fact]
    public async Task ApprovedXssTextIsJsonEscapedAsPlainText()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var text = $"<script>alert(1)</script> привет {Guid.NewGuid():N}";
        using var submitted = await author.Client.PostAsJsonAsync("/api/v1/memorial/memory-book", new { text });
        Assert.Equal(HttpStatusCode.Accepted, submitted.StatusCode);
        var id = await FindStaffIdAsync(moderator, text, "pending");
        using var approved = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/memory-book/{id}/approve", new { });
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var raw = await author.Client.GetStringAsync("/api/v1/public/memorial/memory-book");
        Assert.DoesNotContain("<script>", raw);
        using var json = JsonDocument.Parse(raw);
        Assert.Contains(json.RootElement.GetProperty("items").EnumerateArray(),
            item => item.GetProperty("text").GetString() == text);
    }

    [Fact]
    public async Task HoneypotReturnsSame202AndMarksSpamForStaffOnly()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var text = $"Honeypot запись {Guid.NewGuid():N}";
        using var response = await author.Client.PostAsJsonAsync("/api/v1/memorial/memory-book",
            new { text, website = "http://spam.example" });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Contains("pending", await response.Content.ReadAsStringAsync());
        var id = await FindStaffIdAsync(moderator, text, "pending");
        var staffJson = await moderator.Client.GetStringAsync("/api/v1/moderation/memory-book?status=pending");
        using var json = JsonDocument.Parse(staffJson);
        var entry = json.RootElement.GetProperty("items").EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == id);
        Assert.True(entry.GetProperty("spamSuspected").GetBoolean());
        Assert.DoesNotContain(text, await author.Client.GetStringAsync("/api/v1/public/memorial/memory-book"));
    }

    [Fact]
    public async Task IdempotencyKeyCreatesOnlyOneEntry()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        var text = $"Идемпотентная запись {Guid.NewGuid():N}";
        var key = $"memory-{Guid.NewGuid():N}";
        using var first = await author.Client.PostAsJsonAsync("/api/v1/memorial/memory-book",
            new { text, idempotencyKey = key });
        using var second = await author.Client.PostAsJsonAsync("/api/v1/memorial/memory-book",
            new { text, idempotencyKey = key });
        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.Equal(1, await db.Set<MemoryBookEntry>().CountAsync(item =>
            item.AuthorUserId == author.UserId && item.IdempotencyKey == key));
    }

    [Fact]
    public async Task AuthorCannotModerateAndDeleteRouteDoesNotRemoveEntry()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        using var forbidden = await author.Client.GetAsync("/api/v1/moderation/memory-book");
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        var text = $"Запись без удаления {Guid.NewGuid():N}";
        using var submitted = await author.Client.PostAsJsonAsync("/api/v1/memorial/memory-book", new { text });
        Assert.Equal(HttpStatusCode.Accepted, submitted.StatusCode);
        var id = await FindStaffIdAsync(moderator, text, "pending");
        using var deleted = await moderator.Client.DeleteAsync($"/api/v1/moderation/memory-book/{id}");
        Assert.True(deleted.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.True(await db.Set<MemoryBookEntry>().AnyAsync(item => item.Id == id));
        using var invalid = await moderator.Client.GetAsync("/api/v1/moderation/memory-book?status=unknown");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task RejectRequiresReason()
    {
        using var author = await D1TestHelper.CreateUserAsync(factory);
        using var moderator = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Moderator]);
        var text = $"Причина отклонения {Guid.NewGuid():N}";
        using var submitted = await author.Client.PostAsJsonAsync("/api/v1/memorial/memory-book", new { text });
        Assert.Equal(HttpStatusCode.Accepted, submitted.StatusCode);
        var id = await FindStaffIdAsync(moderator, text, "pending");
        using var rejected = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/memory-book/{id}/reject", new { reason = " " });
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
    }

    private static async Task<Guid> FindStaffIdAsync(TestAccount moderator, string text, string status)
    {
        var json = await moderator.Client.GetStringAsync($"/api/v1/moderation/memory-book?status={status}");
        using var document = JsonDocument.Parse(json);
        return document.RootElement.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("text").GetString() == text).GetProperty("id").GetGuid();
    }
}
