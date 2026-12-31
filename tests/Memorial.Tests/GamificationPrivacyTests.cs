using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Memorial.Api.Modules.Gamification.Application;
using Xunit;

namespace Memorial.Tests;

public sealed class GamificationPrivacyTests(MemorialApiFactory factory) : IClassFixture<MemorialApiFactory>
{
    [Fact]
    public async Task PublicProfileIsHiddenByDefaultAndUnknownUserIs404()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner);
        await G1TestHelper.AddHourAsync(reader, work);
        Assert.True((await G1TestHelper.AchievementAsync(reader, "Первый тихий час")).Earned);
        using var guest = ApiClient.Create(factory);
        using var response = await guest.GetAsync($"/api/v1/users/{reader.UserId}/achievements");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Первый тихий час", raw);
        var payload = JsonSerializer.Deserialize<PublicAchievementsDto>(raw, TestJson.Options);
        Assert.False(payload!.Visible);
        Assert.Null(payload.UserDisplayName);
        Assert.Equal(0, payload.EarnedCount);
        Assert.Empty(payload.Achievements);
        Assert.Equal(HttpStatusCode.NotFound,
            (await guest.GetAsync($"/api/v1/users/{Guid.NewGuid()}/achievements")).StatusCode);
    }

    [Fact]
    public async Task OptInPublicProfileContainsOnlyFiveFieldsOfEarnedAchievements()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner);
        await G1TestHelper.AddHourAsync(reader, work);
        using var settings = await reader.Client.PutAsJsonAsync("/api/v1/gamification/settings",
            new { showPublic = true });
        Assert.Equal(HttpStatusCode.OK, settings.StatusCode);
        var settingsDto = await settings.Content.ReadFromJsonAsync<GamificationSettingsDto>(TestJson.Options);
        Assert.True(settingsDto!.ShowPublic);
        Assert.True(settingsDto.AchievementsEnabled);
        using var guest = ApiClient.Create(factory);
        using var response = await guest.GetAsync($"/api/v1/users/{reader.UserId}/achievements");
        var raw = await response.Content.ReadAsStringAsync();
        var payload = JsonSerializer.Deserialize<PublicAchievementsDto>(raw, TestJson.Options);
        Assert.True(payload!.Visible);
        Assert.False(string.IsNullOrWhiteSpace(payload.UserDisplayName));
        Assert.Equal(payload.Achievements.Count, payload.EarnedCount);
        Assert.Contains(payload.Achievements, item => item.Name == "Первый тихий час");
        Assert.DoesNotContain(payload.Achievements, item => item.Name == "Вневременная библиотека");
        using var json = JsonDocument.Parse(raw);
        foreach (var item in json.RootElement.GetProperty("achievements").EnumerateArray())
        {
            Assert.Equal(["category", "code", "description", "earnedAt", "name"],
                item.EnumerateObject().Select(property => property.Name).Order().ToArray());
        }
    }

    [Fact]
    public async Task HidingAndDisablingAreImmediateAndReenablePreservesEarnedAt()
    {
        using var owner = await D1TestHelper.CreateUserAsync(factory);
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        var work = await G1TestHelper.CreatePublishedWorkAsync(factory, owner);
        await G1TestHelper.AddHourAsync(reader, work);
        var earned = await G1TestHelper.AchievementAsync(reader, "Первый тихий час");
        await reader.Client.PutAsJsonAsync("/api/v1/gamification/settings", new { showPublic = true });
        using var guest = ApiClient.Create(factory);
        using (var response = await reader.Client.PutAsJsonAsync("/api/v1/gamification/settings",
                   new { showPublic = false }))
        {
            Assert.True((await response.Content.ReadFromJsonAsync<GamificationSettingsDto>(TestJson.Options))!.AchievementsEnabled);
        }

        var hidden = await Public(guest, reader.UserId);
        Assert.False(hidden.Visible);
        Assert.Empty(hidden.Achievements);
        await reader.Client.PutAsJsonAsync("/api/v1/gamification/settings",
            new { achievementsEnabled = false, showPublic = true });
        var disabled = await G1TestHelper.MeAsync(reader);
        Assert.False(disabled.Settings.AchievementsEnabled);
        Assert.Empty(disabled.Achievements);
        Assert.False((await Public(guest, reader.UserId)).Visible);
        using var reenabled = await reader.Client.PutAsJsonAsync("/api/v1/gamification/settings",
            new { achievementsEnabled = true });
        Assert.Equal(HttpStatusCode.OK, reenabled.StatusCode);
        var restored = await G1TestHelper.AchievementAsync(reader, "Первый тихий час");
        Assert.True(restored.Earned);
        Assert.Equal(earned.EarnedAt, restored.EarnedAt);
        Assert.True((await Public(guest, reader.UserId)).Visible);
    }

    [Fact]
    public async Task SettingsIgnoreForeignUserIdAndNullDoesNotOverwriteFlags()
    {
        using var reader = await D1TestHelper.CreateUserAsync(factory);
        using var other = await D1TestHelper.CreateUserAsync(factory);
        using var response = await reader.Client.PutAsJsonAsync("/api/v1/gamification/settings", new
        {
            userId = other.UserId,
            achievementsEnabled = (bool?)null,
            showPublic = true
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var own = await response.Content.ReadFromJsonAsync<GamificationSettingsDto>(TestJson.Options);
        Assert.True(own!.AchievementsEnabled);
        Assert.True(own.ShowPublic);
        using var guest = ApiClient.Create(factory);
        Assert.True((await Public(guest, reader.UserId)).Visible);
        Assert.False((await Public(guest, other.UserId)).Visible);
    }

    private static async Task<PublicAchievementsDto> Public(ApiClient client, Guid userId)
    {
        using var response = await client.GetAsync($"/api/v1/users/{userId}/achievements");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        return (await response.Content.ReadFromJsonAsync<PublicAchievementsDto>(TestJson.Options))!;
    }
}
