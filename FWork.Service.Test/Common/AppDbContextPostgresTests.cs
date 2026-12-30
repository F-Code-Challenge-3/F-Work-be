using FWork.Repository;
using Microsoft.EntityFrameworkCore;

namespace FWork.Service.Test.Common;

public class AppDbContextPostgresTests
{
    [PostgresFact]
    public async Task Queries_run_on_postgres()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(PostgresFactAttribute.ConnectionString).Options;
        await using var db = new AppDbContext(options);

        Assert.Equal(1, await db.Database.SqlQuery<int>($"SELECT 1 AS \"Value\"").SingleAsync());
    }
}
