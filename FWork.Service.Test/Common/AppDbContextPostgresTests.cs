using FWork.Repository;
using Microsoft.EntityFrameworkCore;

namespace FWork.Service.Test.Common;

public class AppDbContextPostgresTests
{
    [PostgresFact]
    public async Task Connection_string_reaches_postgres()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(PostgresFactAttribute.ConnectionString).Options;
        await using var db = new AppDbContext(options);

        Assert.True(await db.Database.CanConnectAsync());
    }
}
