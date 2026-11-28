using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Usuarios.Api.Data;

public class UsuariosDesignTimeFactory : IDesignTimeDbContextFactory<UsuariosDbContext>
{
    public UsuariosDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile("appsettings.Development.json", optional: true)
            .Build();

        var optionsBuilder = new DbContextOptionsBuilder<UsuariosDbContext>();
        optionsBuilder.UseSqlServer(configuration.GetConnectionString("UsuariosDb"));
        return new UsuariosDbContext(optionsBuilder.Options);
    }
}
