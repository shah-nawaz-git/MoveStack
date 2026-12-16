using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MoveStack.Infrastructure;
using Xunit;

namespace MoveStack.Api.IntegrationTests;

[Collection(PostgresTestGroup.Name)]
public sealed class HealthTests(PostgresFixture postgres)
{
    [Fact]
    public async Task ReadyHealthCheckReturnsOkAfterDomainModelMigration()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new MoveStackWebApplicationFactory(connectionString);
        using var client = factory.CreateApiHttpClient();

        var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<MoveStackDbContext>();
        var migrations = (await database.Database.GetAppliedMigrationsAsync()).ToArray();
        Assert.Contains(migrations, migration => migration.EndsWith("InitialIdentity", StringComparison.Ordinal));
        Assert.Contains(migrations, migration => migration.EndsWith("DomainModel", StringComparison.Ordinal));
    }
}
