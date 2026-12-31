using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Memorial.Api.Modules.Catalog.Domain;
using Memorial.Api.Modules.Identity.Api;
using Memorial.Api.Modules.Identity.Application;
using Memorial.Api.Modules.Identity.Domain;
using Memorial.Api.Modules.Media.Application;
using Memorial.Api.Modules.Publishing.Application;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Memorial.Tests;

public static class TestJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };
}

public sealed class TestAccount(ApiClient client, Guid userId, string email) : IDisposable
{
    public ApiClient Client { get; } = client;
    public Guid UserId { get; } = userId;
    public string Email { get; } = email;
    public const string Password = "Test-Strong-Passphrase-987!";
    public void Dispose() => Client.Dispose();
}

public static class D1TestHelper
{
    public static async Task<TestAccount> CreateUserAsync(
        MemorialApiFactory factory,
        string[]? roles = null,
        bool confirmed = true)
    {
        var email = $"d1-{Guid.NewGuid():N}@example.test";
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            DisplayName = "Тестовый автор D1"
        };
        using (var scope = factory.Services.CreateScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var result = await manager.CreateAsync(user, TestAccount.Password);
            Assert.True(result.Succeeded, string.Join(", ", result.Errors.Select(error => error.Description)));
            foreach (var role in new[] { MemorialRoles.User }.Concat(roles ?? []))
            {
                result = await manager.AddToRoleAsync(user, role);
                Assert.True(result.Succeeded, string.Join(", ", result.Errors.Select(error => error.Description)));
            }
        }

        var client = ApiClient.Create(factory);
        using var login = await client.PostAsJsonAsync("/api/v1/auth/login", new
        {
            email,
            password = TestAccount.Password,
            rememberMe = false
        });
        if (roles?.Any(MemorialRoles.RequiresMfa) == true)
        {
            var pending = await login.Content.ReadFromJsonAsync<AuthResponse>();
            Assert.Equal("mfaSetupRequired", pending!.Status);
            using var setupResponse = await client.PostAsJsonAsync("/api/v1/auth/mfa/setup", new { ticket = pending.MfaTicket });
            Assert.Equal(HttpStatusCode.OK, setupResponse.StatusCode);
            var setup = await setupResponse.Content.ReadFromJsonAsync<MfaSetupResponse>();
            using var enable = await client.PostAsJsonAsync("/api/v1/auth/mfa/enable", new
            {
                ticket = pending.MfaTicket,
                code = Totp(setup!.SharedKey)
            });
            Assert.Equal(HttpStatusCode.OK, enable.StatusCode);
        }
        else
        {
            Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        }

        if (!confirmed)
        {
            using var scope = factory.Services.CreateScope();
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var tracked = await manager.FindByIdAsync(user.Id.ToString());
            tracked!.EmailConfirmed = false;
            Assert.True((await manager.UpdateAsync(tracked)).Succeeded);
        }

        return new TestAccount(client, user.Id, email);
    }

    public static async Task<StudioWorkDto> CreateWorkAsync(
        TestAccount account,
        string title = "Тестовая книга",
        string accessModel = "free",
        bool restrictCopying = false,
        bool isMemorial = false)
    {
        using var response = await account.Client.PostAsJsonAsync("/api/v1/studio/works", new
        {
            title,
            type = "prose",
            annotation = "Аннотация",
            accessModel,
            restrictCopying,
            isMemorial
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StudioWorkDto>(TestJson.Options))!;
    }

    public static async Task<StudioPartDto> CreatePartAsync(
        TestAccount account,
        Guid workId,
        string title = "Первая глава")
    {
        using var response = await account.Client.PostAsJsonAsync($"/api/v1/studio/works/{workId}/parts", new { title });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StudioPartDto>(TestJson.Options))!;
    }

    public static async Task<StudioVersionDto> SaveDraftAsync(
        TestAccount account,
        Guid partId,
        params object[] blocks)
    {
        using var response = await account.Client.PutAsJsonAsync($"/api/v1/studio/parts/{partId}/draft", new
        {
            blocks,
            changeSummary = "Тестовая редакция"
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StudioVersionDto>(TestJson.Options))!;
    }

    public static object TextBlock(string text, string? blockId = null)
    {
        return new
        {
            blockId = blockId ?? Guid.NewGuid().ToString("N"),
            type = "text",
            text,
            level = (int?)null,
            mediaAssetId = (Guid?)null,
            imageUrl = (string?)null,
            alt = (string?)null,
            caption = (string?)null,
            source = (string?)null,
            rights = (string?)null,
            width = (int?)null,
            height = (int?)null,
            isExternal = false
        };
    }

    public static object ImageBlock(Guid mediaId, string? alt = "Изображение", string? imageUrl = null)
    {
        return new
        {
            blockId = Guid.NewGuid().ToString("N"),
            type = "image",
            text = (string?)null,
            level = (int?)null,
            mediaAssetId = mediaId,
            imageUrl,
            alt,
            caption = "Подпись",
            source = "Источник",
            rights = "Права подтверждены",
            width = 1,
            height = 1,
            isExternal = false
        };
    }

    public static async Task<StudioWorkDto> SubmitAsync(TestAccount account, Guid workId)
    {
        using var response = await account.Client.PostAsJsonAsync(
            $"/api/v1/studio/works/{workId}/submit-review",
            new { rightsConfirmed = true });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StudioWorkDto>(TestJson.Options))!;
    }

    public static async Task<StudioWorkDto> ApproveAsync(TestAccount moderator, Guid workId)
    {
        using var response = await moderator.Client.PostAsJsonAsync(
            $"/api/v1/moderation/submissions/{workId}/approve", new { note = "Проверено" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<StudioWorkDto>(TestJson.Options))!;
    }

    public static async Task<StudioWorkDto> PublishAsync(
        TestAccount author,
        TestAccount moderator,
        Guid workId)
    {
        await SubmitAsync(author, workId);
        return await ApproveAsync(moderator, workId);
    }

    public static async Task<string> ProblemCodeAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("code").GetString()!;
    }

    private static string Totp(string base32Key)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = new StringBuilder();
        foreach (var character in base32Key.TrimEnd('=').ToUpperInvariant())
            bits.Append(Convert.ToString(alphabet.IndexOf(character), 2).PadLeft(5, '0'));
        var bytes = new byte[bits.Length / 8];
        for (var index = 0; index < bytes.Length; index++)
            bytes[index] = Convert.ToByte(bits.ToString(index * 8, 8), 2);
        Span<byte> counter = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(counter, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        using var hmac = new HMACSHA1(bytes);
        var hash = hmac.ComputeHash(counter.ToArray());
        var offset = hash[^1] & 0x0f;
        var binary = ((hash[offset] & 0x7f) << 24) | (hash[offset + 1] << 16) |
                     (hash[offset + 2] << 8) | hash[offset + 3];
        return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }
}

public static class D1HttpClientExtensions
{
    public static Task<HttpResponseMessage> PutAsJsonAsync<T>(this ApiClient client, string uri, T value)
    {
        return client.PutAsync(uri, JsonContent.Create(value));
    }

    public static async Task<string> GetStringAsync(this ApiClient client, string uri)
    {
        using var response = await client.GetAsync(uri);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }
}
