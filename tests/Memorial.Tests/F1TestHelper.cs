using System.Net;
using System.Net.Http.Json;
using Memorial.Api.Modules.Publishing.Application;
using Xunit;

namespace Memorial.Tests;

public sealed record F1TwoPartWork(
    StudioWorkDto Work,
    StudioPartDto FirstPart,
    StudioPartDto SecondPart,
    StudioVersionDto FirstVersion,
    StudioVersionDto SecondVersion);

public static class F1TestHelper
{
    public static Task<HttpResponseMessage> CreateMoratoriumAsync(
        TestAccount staff,
        string targetType,
        Guid targetId,
        double? durationHours = null,
        bool isIndefinite = false,
        string reasonText = "Необходима дополнительная проверка",
        string reasonCode = "other-policy",
        string? internalNote = "Внутренняя служебная заметка",
        DateTimeOffset? startsAt = null)
    {
        return staff.Client.PostAsJsonAsync("/api/v1/moderation/moratoriums", new
        {
            targetType,
            targetId,
            reasonCode,
            reasonText,
            internalNote,
            durationHours,
            isIndefinite,
            startsAt
        });
    }

    public static async Task<HttpResponseMessage> CreateMoratoriumWithKeyAsync(
        TestAccount staff,
        Guid workId,
        string key)
    {
        var token = await staff.Client.GetAntiforgeryTokenAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/moderation/moratoriums")
        {
            Content = JsonContent.Create(new
            {
                targetType = "work",
                targetId = workId,
                reasonCode = "other-policy",
                reasonText = "Идемпотентная проверка моратория",
                internalNote = "Секретная внутренняя заметка"
            })
        };
        request.Headers.Add("X-XSRF-TOKEN", token);
        request.Headers.Add("Idempotency-Key", key);
        return await staff.Client.SendAsync(request);
    }

    public static async Task<E1Work> PublishedAsync(
        MediaApiFactory factory,
        TestAccount author,
        TestAccount moderator,
        string title)
    {
        return await E1TestHelper.CreatePublishedWorkAsync(factory, author, moderator, title);
    }

    public static async Task<F1TwoPartWork> PublishedTwoPartsAsync(
        MediaApiFactory factory,
        TestAccount author,
        TestAccount moderator,
        string title,
        string hiddenPartTitle)
    {
        var first = await E1TestHelper.CreatePublishedWorkAsync(factory, author, moderator, title);
        var second = await D1TestHelper.CreatePartAsync(author, first.Work.Id, hiddenPartTitle);
        var secondVersion = await D1TestHelper.SaveDraftAsync(author, second.Id,
            D1TestHelper.TextBlock($"Текст второй главы {title}"));
        await D1TestHelper.PublishAsync(author, moderator, first.Work.Id);
        return new F1TwoPartWork(first.Work, first.Part, second, first.Version, secondVersion);
    }

    public static async Task AddToLibraryAsync(TestAccount reader, Guid workId)
    {
        using var response = await reader.Client.PutAsJsonAsync($"/api/v1/library/items/{workId}", new
        {
            shelf = "reading",
            isFavorite = true
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
