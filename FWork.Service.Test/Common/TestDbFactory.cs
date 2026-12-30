using FWork.Repository;
using Microsoft.EntityFrameworkCore;

namespace FWork.Service.Test.Common;

internal static class TestDbFactory
{
    public static AppDbContext CreateInMemory() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);
}
