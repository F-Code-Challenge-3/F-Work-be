using Microsoft.EntityFrameworkCore;

namespace FWork.Repository;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options);
