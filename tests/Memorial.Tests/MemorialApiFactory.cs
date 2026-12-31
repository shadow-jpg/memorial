using Memorial.Api.Infrastructure.Persistence;
using Memorial.Api.Modules.Catalog.Infrastructure;
using Memorial.Api.Modules.Gamification.Infrastructure;
using Memorial.Api.Modules.Identity.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace Memorial.Tests;

public class MemorialApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string DefaultServerConnection =
        "Host=localhost;Port=55432;Database=postgres;Username=postgres;SSL Mode=Disable";

    private readonly NpgsqlConnectionStringBuilder _serverConnection;

    public MemorialApiFactory()
    {
        var configuredConnection = Environment.GetEnvironmentVariable("MEMORIAL_TEST_POSTGRES");
        _serverConnection = new NpgsqlConnectionStringBuilder(
            string.IsNullOrWhiteSpace(configuredConnection) ? DefaultServerConnection : configuredConnection)
        {
            Database = "postgres"
        };
        DatabaseName = $"memorial_test_{Guid.NewGuid():N}";
        ConnectionString = new NpgsqlConnectionStringBuilder(_serverConnection.ConnectionString)
        {
            Database = DatabaseName
        }.ConnectionString;
    }

    public string DatabaseName { get; }

    public string ConnectionString { get; }

    public async Task InitializeAsync()
    {
        try
        {
            await using (var connection = new NpgsqlConnection(_serverConnection.ConnectionString))
            {
                await connection.OpenAsync();
                await using var command = new NpgsqlCommand($"CREATE DATABASE \"{DatabaseName}\"", connection);
                await command.ExecuteNonQueryAsync();
            }

            _ = Services;
            using var scope = Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<MemorialDbContext>();
            await dbContext.Database.MigrateAsync();
            await RoleSeeder.SeedAsync(Services);
            await PublicContentSeeder.SeedAsync(Services);
            await GamificationAndRecommendationsSeeder.SeedAsync(Services);
        }
        catch
        {
            await DropDatabaseAsync();
            throw;
        }
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await DropDatabaseAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:DefaultConnection", ConnectionString);
        builder.UseSetting("Security:RequireHttps", "false");
        builder.UseSetting("ForwardedHeaders:Enabled", "false");
        builder.UseSetting("RateLimiting:AuthPermitLimit", "10000");
        builder.UseSetting("Logging:LogLevel:Default", "Warning");
        builder.UseSetting("Logging:LogLevel:Microsoft.AspNetCore", "Warning");
        builder.UseSetting("PublicSite:BaseUrl", "http://localhost:4200");
        builder.UseSetting("RateLimiting:GlobalPermitLimit", "100000");
        builder.UseSetting("RateLimiting:AuthPermitLimit", "100000");
        builder.UseSetting("RateLimiting:AccountPermitLimit", "100000");
        builder.UseSetting("S3:Endpoint", string.Empty);
        builder.UseSetting("S3:Bucket", string.Empty);
        builder.UseSetting("S3:AccessKey", string.Empty);
        builder.UseSetting("S3:SecretKey", string.Empty);
        builder.ConfigureServices(ConfigureTestServices);
    }

    protected virtual void ConfigureTestServices(IServiceCollection services)
    {
    }

    private async Task DropDatabaseAsync()
    {
        await using var connection = new NpgsqlConnection(_serverConnection.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            $"DROP DATABASE IF EXISTS \"{DatabaseName}\" WITH (FORCE)",
            connection);
        await command.ExecuteNonQueryAsync();
    }
}
