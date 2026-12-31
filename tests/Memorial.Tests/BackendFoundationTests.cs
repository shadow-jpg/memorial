using System.Net;
using Memorial.Api.Infrastructure.Logging;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Xunit;

namespace Memorial.Tests;

public sealed class BackendFoundationTests(MemorialApiFactory factory) : IClassFixture<MemorialApiFactory>
{
    [Fact]
    public async Task InitialMigrationAndPostgresExtensionAreApplied()
    {
        await using var connection = new NpgsqlConnection(factory.ConnectionString);
        await connection.OpenAsync();

        var historyTable = await ScalarAsync<string>(connection, """
            SELECT table_name
            FROM information_schema.tables
            WHERE table_schema = 'public'
              AND table_name IN ('__EFMigrationsHistory', '__ef_migrations_history')
            """);
        Assert.False(string.IsNullOrWhiteSpace(historyTable));

        var migrationCount = await ScalarAsync<long>(connection, $"""
            SELECT COUNT(*)
            FROM "{historyTable}"
            WHERE migration_id LIKE '%_InitialCreate'
            """);
        Assert.Equal(1, migrationCount);

        var hasTrgm = await ScalarAsync<bool>(connection, """
            SELECT EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'pg_trgm')
            """);
        Assert.True(hasTrgm);
    }

    [Fact]
    public async Task RoleSeederCreatesAllFoundationRoles()
    {
        await using var connection = new NpgsqlConnection(factory.ConnectionString);
        await connection.OpenAsync();
        var roleCount = await ScalarAsync<long>(connection, """
            SELECT COUNT(*)
            FROM "AspNetRoles"
            WHERE name IN ('User', 'Moderator', 'MemorialEditor', 'LegalReviewer', 'Admin')
            """);
        Assert.Equal(5, roleCount);
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task HealthEndpointsReturnSuccess(string path)
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("Host=", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CorrelationIdIsPreservedWhenValidHeaderIsProvided()
    {
        const string correlationId = "backend-foundation-test-01";
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add(CorrelationIdMiddleware.HeaderName, correlationId);

        using var response = await client.SendAsync(request);

        Assert.Equal(correlationId, response.Headers.GetValues(CorrelationIdMiddleware.HeaderName).Single());
    }

    [Fact]
    public async Task CorrelationIdIsGeneratedWhenHeaderIsMissing()
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/health/live");

        var correlationId = response.Headers.GetValues(CorrelationIdMiddleware.HeaderName).Single();
        Assert.True(Guid.TryParseExact(correlationId, "N", out _));
    }

    [Theory]
    [InlineData("/api/v1/account/me")]
    [InlineData("/api/v1/moderation/access")]
    public async Task ProtectedApiReturns401WithoutRedirectForGuest(string path)
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public async Task AntiforgeryEndpointReturnsReadableCookieAndRequestToken()
    {
        using var client = ApiClient.Create(factory);
        var token = await client.GetAntiforgeryTokenAsync();

        Assert.False(string.IsNullOrWhiteSpace(token));
    }

    [Fact]
    public async Task UnsafeApiRequestWithoutAntiforgeryTokenIsRejected()
    {
        using var client = ApiClient.Create(factory);
        using var response = await client.PostWithoutAntiforgeryAsync(
            "/api/v1/auth/login",
            new StringContent("{}", System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UnsafeApiRequestWithAntiforgeryTokenReachesEndpoint()
    {
        using var client = ApiClient.Create(factory);
        using var response = await client.PostAsJsonAsync(
            "/api/v1/auth/login",
            new { email = "missing-foundation@example.test", password = "Not-The-Right-Password-42" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        var result = await command.ExecuteScalarAsync();
        Assert.NotNull(result);
        return (T)result;
    }
}
