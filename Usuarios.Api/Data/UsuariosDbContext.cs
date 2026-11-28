using Microsoft.EntityFrameworkCore;
using Usuarios.Api.Models;

namespace Usuarios.Api.Data;

public class UsuariosDbContext : DbContext
{
    public UsuariosDbContext(DbContextOptions<UsuariosDbContext> options)
        : base(options)
    {
    }

    public DbSet<PerfilUsuario> Perfiles => Set<PerfilUsuario>();
    public DbSet<HistorialCambioPerfil> HistorialCambios => Set<HistorialCambioPerfil>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<PerfilUsuario>(entity =>
        {
            entity.ToTable("Perfiles");
            entity.HasKey(p => p.Id);
            entity.HasIndex(p => p.UsuarioId).IsUnique();
            entity.HasIndex(p => p.Correo).IsUnique();
        });

        modelBuilder.Entity<HistorialCambioPerfil>(entity =>
        {
            entity.ToTable("HistorialCambiosPerfil");
            entity.HasKey(h => h.Id);
            entity.HasIndex(h => h.UsuarioId);

            entity.HasOne(h => h.PerfilUsuario)
                .WithMany(p => p.HistorialCambios)
                .HasForeignKey(h => h.PerfilUsuarioId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
