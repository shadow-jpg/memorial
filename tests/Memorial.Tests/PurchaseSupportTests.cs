using System.Net;
using System.Net.Http.Json;
using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Gamification.Application;
using Memorial.Api.Modules.Gamification.Domain;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Reading.Application;
using Memorial.Api.Modules.Reading.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public sealed class PurchaseSupportTests(MemorialApiFactory factory) : IClassFixture<MemorialApiFactory>
{
    [Fact]
    public async Task PurchaseEndpointsEnforceAdminAndValidateTargets()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        using var admin = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Admin]);
        using var guest = ApiClient.Create(factory);
        var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, accessModel: AccessModel.Paid);
        Assert.Equal(HttpStatusCode.Forbidden, (await Register(reader, reader.UserId, work.WorkId)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PostAsJsonAsync("/api/v1/gamification/purchases", new
        {
            userId = reader.UserId,
            workId = work.WorkId
        })).StatusCode);
        using var invalid = await admin.Client.PostAsJsonAsync("/api/v1/gamification/purchases", new
        {
            userId = "not-a-guid",
            workId = work.WorkId
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var missing = await Register(admin, Guid.NewGuid(), work.WorkId);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("purchase_target_not_found", await D1TestHelper.ProblemCodeAsync(missing));
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.Client.PostAsJsonAsync($"/api/v1/gamification/purchases/{Guid.NewGuid()}/refund", new { })).StatusCode);
    }

    [Fact]
    public async Task PurchaseGrantsPaidAccessAndDeduplicatesActiveAndIdempotentRequests()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        using var admin = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Admin]);
        var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, accessModel: AccessModel.Paid);
        var contentUrl = $"/api/v1/reader/works/{work.WorkId}/parts/{work.PartId}/content";
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.Client.GetAsync(contentUrl)).StatusCode);
        PurchaseRecordDto first;
        using (var response = await Register(admin, reader.UserId, work.WorkId, "g1-idempotency"))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            first = (await response.Content.ReadFromJsonAsync<PurchaseRecordDto>(TestJson.Options))!;
            Assert.Equal(work.AuthorId, first.AuthorId);
            Assert.Null(first.RefundedAt);
        }

        using var content = await reader.Client.GetAsync(contentUrl);
        Assert.Equal(HttpStatusCode.OK, content.StatusCode);
        var readerContent = await content.Content.ReadFromJsonAsync<ReaderPartContentDto>(TestJson.Options);
        Assert.NotEmpty(readerContent!.Blocks);
        Assert.False(string.IsNullOrWhiteSpace(readerContent.DeliveryToken));
        using (var scope = factory.Services.CreateScope())
        {
            var access = scope.ServiceProvider.GetRequiredService<IWorkAccessService>();
            Assert.True(await access.HasFullAccessAsync(reader.UserId, work.WorkId));
        }

        Assert.True((await G1TestHelper.AchievementAsync(reader, "Жест поддержки")).Earned);
        Assert.Equal(1, (await G1TestHelper.MeAsync(reader)).Totals.DistinctPurchasedWorks);
        using var repeated = await Register(admin, reader.UserId, work.WorkId, "another-key");
        Assert.Equal(first.Id, (await repeated.Content.ReadFromJsonAsync<PurchaseRecordDto>(TestJson.Options))!.Id);
        using var sameKey = await Register(admin, reader.UserId, work.WorkId, "g1-idempotency");
        Assert.Equal(first.Id, (await sameKey.Content.ReadFromJsonAsync<PurchaseRecordDto>(TestJson.Options))!.Id);
        using var verificationScope = factory.Services.CreateScope();
        var db = verificationScope.ServiceProvider.GetRequiredService<MemorialDbContext>();
        Assert.Equal(1, await db.Set<PurchaseRecord>().CountAsync(item =>
            item.UserId == reader.UserId && item.WorkId == work.WorkId));
        Assert.False((await G1TestHelper.AchievementAsync(reader, "Личное собрание")).Earned);
    }

    [Fact]
    public async Task FiveDifferentBooksAndThreeAuthorsUnlockOnlyDistinctSupportRules()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        using var admin = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Admin]);
        for (var index = 0; index < 5; index++)
        {
            using var owner = await D1TestHelper.CreateUserAsync(factory);
            var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, accessModel: AccessModel.Paid);
            using var response = await Register(admin, reader.UserId, work.WorkId, $"g1-five-{index}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        var me = await G1TestHelper.MeAsync(reader);
        Assert.Equal(5, me.Totals.DistinctPurchasedWorks);
        Assert.Equal(5, me.Totals.DistinctSupportedAuthors);
        Assert.True(Assert.Single(me.Achievements, item => item.Name == "Личное собрание").Earned);
        Assert.True(Assert.Single(me.Achievements, item => item.Name == "Друг независимых голосов").Earned);
    }

    [Fact]
    public async Task RefundRevokesOnlyFallingSupportAchievementsAndPaidAccess()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        using var admin = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Admin]);
        var purchases = new List<(G1Work Work, Guid PurchaseId)>();
        for (var index = 0; index < 5; index++)
        {
            using var owner = await D1TestHelper.CreateUserAsync(factory);
            var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, accessModel: AccessModel.Paid);
            using var response = await Register(admin, reader.UserId, work.WorkId);
            var purchase = await response.Content.ReadFromJsonAsync<PurchaseRecordDto>(TestJson.Options);
            purchases.Add((work, purchase!.Id));
        }

        await G1TestHelper.AddHourAsync(reader, purchases[0].Work);
        var hourBefore = await G1TestHelper.AchievementAsync(reader, "Первый тихий час");
        Assert.True((await G1TestHelper.AchievementAsync(reader, "Личное собрание")).Earned);
        DateTimeOffset refundedAt;
        using (var response = await admin.Client.PostAsJsonAsync(
                   $"/api/v1/gamification/purchases/{purchases[0].PurchaseId}/refund", new { }))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var refund = await response.Content.ReadFromJsonAsync<RefundPurchaseResponse>(TestJson.Options);
            Assert.True(refund!.Refunded);
            Assert.NotNull(refund.RefundedAt);
            refundedAt = refund.RefundedAt!.Value;
        }

        var me = await G1TestHelper.MeAsync(reader);
        Assert.Equal(4, me.Totals.DistinctPurchasedWorks);
        Assert.False(Assert.Single(me.Achievements, item => item.Name == "Личное собрание").Earned);
        Assert.True(Assert.Single(me.Achievements, item => item.Name == "Друг независимых голосов").Earned);
        var hourAfter = Assert.Single(me.Achievements, item => item.Name == "Первый тихий час");
        Assert.True(hourAfter.Earned);
        Assert.Equal(hourBefore.EarnedAt, hourAfter.EarnedAt);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            Assert.False(await db.Set<UserAchievement>().AnyAsync(item =>
                item.UserId == reader.UserId && item.AchievementDefinition.Code == "support-5-works"));
        }

        var contentUrl = $"/api/v1/reader/works/{purchases[0].Work.WorkId}/parts/{purchases[0].Work.PartId}/content";
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.Client.GetAsync(contentUrl)).StatusCode);
        using var repeated = await admin.Client.PostAsJsonAsync(
            $"/api/v1/gamification/purchases/{purchases[0].PurchaseId}/refund", new { });
        var repeatedRefund = await repeated.Content.ReadFromJsonAsync<RefundPurchaseResponse>(TestJson.Options);
        Assert.Equal(refundedAt, repeatedRefund!.RefundedAt);
    }

    [Fact]
    public async Task RefundingLastBookOfAuthorCanRevokeAuthorSupportRule()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        using var admin = await D1TestHelper.CreateUserAsync(factory, [MemorialRoles.Admin]);
        var purchaseIds = new List<Guid>();
        for (var index = 0; index < 3; index++)
        {
            using var owner = await D1TestHelper.CreateUserAsync(factory);
            var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner, accessModel: AccessModel.Paid);
            using var response = await Register(admin, reader.UserId, work.WorkId);
            purchaseIds.Add((await response.Content.ReadFromJsonAsync<PurchaseRecordDto>(TestJson.Options))!.Id);
        }

        Assert.True((await G1TestHelper.AchievementAsync(reader, "Друг независимых голосов")).Earned);
        using var refund = await admin.Client.PostAsJsonAsync(
            $"/api/v1/gamification/purchases/{purchaseIds[0]}/refund", new { });
        Assert.Equal(HttpStatusCode.OK, refund.StatusCode);
        var me = await G1TestHelper.MeAsync(reader);
        Assert.Equal(2, me.Totals.DistinctSupportedAuthors);
        Assert.False(Assert.Single(me.Achievements, item => item.Name == "Друг независимых голосов").Earned);
    }

    [Fact]
    public void PurchaseModelHasNoMoneyFields()
    {
        var forbiddenNames = new[] { "Price", "Amount", "Sum", "Cost", "Money", "Currency" };
        var properties = typeof(PurchaseRecord).GetProperties();
        Assert.DoesNotContain(properties, property =>
            property.PropertyType is not null &&
            (property.PropertyType == typeof(decimal) || property.PropertyType == typeof(double) ||
             property.PropertyType == typeof(float)) &&
            forbiddenNames.Contains(property.Name, StringComparer.OrdinalIgnoreCase));
        Assert.DoesNotContain(properties, property => forbiddenNames.Contains(property.Name, StringComparer.OrdinalIgnoreCase));
    }

    private static Task<HttpResponseMessage> Register(
        TestAccount admin,
        Guid userId,
        Guid workId,
        string? idempotencyKey = null)
    {
        return admin.Client.PostAsJsonAsync("/api/v1/gamification/purchases", new
        {
            userId,
            workId,
            externalReference = "g1-confirmed-external-transaction",
            idempotencyKey
        });
    }
}
