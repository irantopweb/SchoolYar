using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using SchoolYar.Domain.Common;

namespace SchoolYar.Infrastructure.Data;

/// <summary>
/// کارخانه Design-time برای dotnet ef migrations؛ فقط برای ابزارهای توسعه است.
/// </summary>
public class SchoolYarDbContextFactory : IDesignTimeDbContextFactory<SchoolYarDbContext>
{
    public SchoolYarDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<SchoolYarDbContext>();
        var connectionString = Environment.GetEnvironmentVariable("SchoolYar_Design_Time_Connection")
            ?? "Server=.;Database=SchoolYar_DesignTime;Trusted_Connection=True;TrustServerCertificate=True";
        optionsBuilder.UseSqlServer(connectionString);
        return new SchoolYarDbContext(optionsBuilder.Options, new NullCurrentUser());
    }

    private sealed class NullCurrentUser : ICurrentUser
    {
        public Guid? UserId => null;
        public string? UserName => null;
        public string? FullName => null;
        public string? ActiveRole => null;
        public Guid? SchoolId => null;
        public bool IsPlatformAdmin => true;
        public bool IsAuthenticated => false;
    }
}