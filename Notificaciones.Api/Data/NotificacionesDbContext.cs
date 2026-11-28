using Microsoft.EntityFrameworkCore;
using Notificaciones.Api.Models;

namespace Notificaciones.Api.Data;

public class NotificacionesDbContext : DbContext
{
    public NotificacionesDbContext(DbContextOptions<NotificacionesDbContext> options)
        : base(options)
    {
    }

    public DbSet<EnvioCorreo> EnviosCorreo => Set<EnvioCorreo>();
    public DbSet<PlantillaCorreo> Plantillas => Set<PlantillaCorreo>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<EnvioCorreo>(entity =>
        {
            entity.ToTable("EnviosCorreo");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.UsuarioId);
            entity.HasIndex(e => e.FechaIntentoUtc);
        });

        modelBuilder.Entity<PlantillaCorreo>(entity =>
        {
            entity.ToTable("Plantillas");
            entity.HasKey(p => p.Id);
            entity.HasIndex(p => p.Codigo).IsUnique();

            entity.HasData(
                new PlantillaCorreo
                {
                    Id = 1,
                    Codigo = "BIENVENIDA",
                    AsuntoPredeterminado = "Bienvenido al Sistema Comercial Distribuido",
                    CuerpoHtml = "<h2>¡Hola {{Nombre}}!</h2><p>Tu cuenta ha sido registrada exitosamente con el rol <strong>Cliente</strong>.</p><p>Ya puedes iniciar sesión y gestionar tu perfil de forma segura.</p>",
                    Activa = true
                },
                new PlantillaCorreo
                {
                    Id = 2,
                    Codigo = "RECUPERACION",
                    AsuntoPredeterminado = "Recuperación de contraseña - Sistema Comercial",
                    CuerpoHtml = "<h2>Solicitud de restablecimiento de contraseña</h2><p>Hola {{Nombre}},</p><p>Recibimos una solicitud para restablecer tu contraseña. Este enlace es de un solo uso y tiene vigencia limitada:</p><p><a href=\"{{Enlace}}\" style=\"display:inline-block;padding:10px 18px;background:#0d6efd;color:#ffffff;text-decoration:none;border-radius:6px;\">Restablecer contraseña</a></p><p>Si no solicitaste este cambio, ignora este correo.</p>",
                    Activa = true
                },
                new PlantillaCorreo
                {
                    Id = 3,
                    Codigo = "PERFIL_ACTUALIZADO",
                    AsuntoPredeterminado = "Aviso de modificación de perfil",
                    CuerpoHtml = "<h2>Perfil actualizado</h2><p>Hola {{Nombre}},</p><p>Te informamos que tus datos personales fueron actualizados el {{Fecha}} (UTC).</p><p>Campos modificados: {{Detalle}}.</p><p>Si no reconoces esta actividad, cambia tu contraseña inmediatamente.</p>",
                    Activa = true
                }
            );
        });
    }
}
