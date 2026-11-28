using System.ComponentModel.DataAnnotations;

namespace Notificaciones.Api.Models;

/// <summary>
/// Registro de auditoría de correos enviados por Notificaciones.Api.
/// Por seguridad, NUNCA almacena contraseñas, tokens ni enlaces de recuperación.
/// </summary>
public class EnvioCorreo
{
    public int Id { get; set; }

    /// <summary>
    /// Identificador compartido del usuario (sin clave foránea entre bases de datos).
    /// </summary>
    [MaxLength(100)]
    public string? UsuarioId { get; set; }

    [Required]
    [MaxLength(256)]
    public string Destinatario { get; set; } = string.Empty;

    [Required]
    [MaxLength(60)]
    public string TipoNotificacion { get; set; } = string.Empty;

    [Required]
    [MaxLength(200)]
    public string Asunto { get; set; } = string.Empty;

    /// <summary>
    /// Estado del intento de envío: "Enviado" o "Fallido".
    /// </summary>
    [Required]
    [MaxLength(30)]
    public string Estado { get; set; } = string.Empty;

    /// <summary>
    /// Resumen sanitizado del error en caso de fallo (sin credenciales ni tokens).
    /// </summary>
    [MaxLength(500)]
    public string? MensajeError { get; set; }

    public DateTime FechaIntentoUtc { get; set; } = DateTime.UtcNow;
}
