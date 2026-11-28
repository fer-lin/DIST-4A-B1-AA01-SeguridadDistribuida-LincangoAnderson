using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Notificaciones.Api.Data;

public class NotificacionesDesignTimeFactory : IDesignTimeDbContextFactory<NotificacionesDbContext>
{
    public NotificacionesDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .Build();

        var optionsBuilder = new DbContextOptionsBuilder<NotificacionesDbContext>();
        optionsBuilder.UseSqlServer(configuration.GetConnectionString("NotificacionesDb"));
        return new NotificacionesDbContext(optionsBuilder.Options);
    }
}
