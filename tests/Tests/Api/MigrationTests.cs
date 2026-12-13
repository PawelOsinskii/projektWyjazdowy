using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Tests.Api;

[Collection("api")]
public class MigrationTests(ApiFactory api)
{
    [Fact]
    public async Task Startup_applies_all_migrations_to_the_test_database()
    {
        await using var db = api.CreateDb();
        Assert.Equal("wyjazdy_tests", db.Database.GetDbConnection().Database);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.NotEmpty(await db.Database.GetAppliedMigrationsAsync());
    }

    [Fact]
    public async Task Trip_list_works_on_a_migrated_database()
    {
        var r = await api.CreateClient().GetAsync("/api/trips");
        r.EnsureSuccessStatusCode();
    }
}
