using System.Net.Http.Json;
using Memorial.Api.Modules.Identity.Api;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Memorial.Tests;

public sealed class ApiClient : IDisposable
{
    private readonly HttpClient _client;
    private string? _antiforgeryToken;

    private ApiClient(HttpClient client)
    {
        _client = client;
    }

    public static ApiClient Create(WebApplicationFactory<Program> factory)
    {
        return new ApiClient(factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true
        }));
    }

    public Task<HttpResponseMessage> GetAsync(string requestUri)
    {
        return _client.GetAsync(requestUri);
    }

    public Task<HttpResponseMessage> PostWithoutAntiforgeryAsync(string requestUri, HttpContent? content = null)
    {
        return _client.PostAsync(requestUri, content);
    }

    public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        return _client.SendAsync(request);
    }

    public async Task<HttpResponseMessage> SendWithXsrfAsync(
        HttpMethod method,
        string url,
        HttpContent? content,
        params (string Name, string Value)[] extraHeaders)
    {
        var token = await GetAntiforgeryTokenAsync();
        using var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.Add("X-XSRF-TOKEN", token);
        foreach (var (name, value) in extraHeaders) request.Headers.Add(name, value);
        return await _client.SendAsync(request);
    }

    public async Task<HttpResponseMessage> PostAsync(string requestUri, HttpContent? content = null)
    {
        var token = await GetAntiforgeryTokenAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, requestUri)
        {
            Content = content
        };
        request.Headers.Add("X-XSRF-TOKEN", token);
        return await _client.SendAsync(request);
    }

    public Task<HttpResponseMessage> PostAsJsonAsync<T>(string requestUri, T value)
    {
        return PostAsync(requestUri, JsonContent.Create(value));
    }

    public Task<HttpResponseMessage> PutAsync(string requestUri, HttpContent? content = null)
    {
        return SendWithAntiforgeryAsync(HttpMethod.Put, requestUri, content);
    }

    public Task<HttpResponseMessage> PatchAsync(string requestUri, HttpContent? content = null)
    {
        return SendWithAntiforgeryAsync(HttpMethod.Patch, requestUri, content);
    }

    public Task<HttpResponseMessage> DeleteAsync(string requestUri, HttpContent? content = null)
    {
        return SendWithAntiforgeryAsync(HttpMethod.Delete, requestUri, content);
    }

    public async Task<string> RefreshAntiforgeryAsync()
    {
        _antiforgeryToken = null;
        return await GetAntiforgeryTokenAsync();
    }

    public async Task<string> GetAntiforgeryTokenAsync()
    {
        if (_antiforgeryToken is not null)
        {
            return _antiforgeryToken;
        }

        using var response = await _client.GetAsync("/api/v1/auth/antiforgery");
        response.EnsureSuccessStatusCode();
        AssertXsrfCookie(response);
        var payload = await response.Content.ReadFromJsonAsync<AntiforgeryResponse>();
        Assert.NotNull(payload);
        Assert.False(string.IsNullOrWhiteSpace(payload.Token));
        _antiforgeryToken = payload.Token;
        return _antiforgeryToken;
    }

    public void Dispose()
    {
        _client.Dispose();
    }

    private async Task<HttpResponseMessage> SendWithAntiforgeryAsync(
        HttpMethod method,
        string requestUri,
        HttpContent? content)
    {
        var token = await GetAntiforgeryTokenAsync();
        using var request = new HttpRequestMessage(method, requestUri)
        {
            Content = content
        };
        request.Headers.Add("X-XSRF-TOKEN", token);
        return await _client.SendAsync(request);
    }

    private static void AssertXsrfCookie(HttpResponseMessage response)
    {
        var cookies = response.Headers.GetValues("Set-Cookie");
        Assert.Contains(cookies, cookie => cookie.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal));
    }
}
