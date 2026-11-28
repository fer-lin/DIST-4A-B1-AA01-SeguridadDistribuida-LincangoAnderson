using System.ComponentModel.DataAnnotations;

namespace Notificaciones.Api.DTOs;

public class EnviarBienvenidaRequest
{
    [Required]
    [MaxLength(100)]
    public string UsuarioId { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [MaxLength(256)]
    public string Correo { get; set; } = string.Empty;

    [Required]
    [MaxLength(150)]
    public string NombreCompleto { get; set; } = string.Empty;
}

public class EnviarRecuperacionRequest
{
    [Required]
    [MaxLength(100)]
    public string UsuarioId { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [MaxLength(256)]
    public string Correo { get; set; } = string.Empty;

    [Required]
    [MaxLength(150)]
    public string NombreCompleto { get; set; } = string.Empty;

    [Required]
    [Url]
    [MaxLength(2048)]
    public string EnlaceRecuperacion { get; set; } = string.Empty;
}

public class EnviarCambioPerfilRequest
{
    [Required]
    [MaxLength(100)]
    public string UsuarioId { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [MaxLength(256)]
    public string Correo { get; set; } = string.Empty;

    [Required]
    [MaxLength(150)]
    public string NombreCompleto { get; set; } = string.Empty;

    [MaxLength(500)]
    public string CamposModificados { get; set; } = "Datos personales";
}

public class NotificacionResponse
{
    public int EnvioId { get; set; }
    public bool Enviado { get; set; }
    public string Estado { get; set; } = string.Empty;
    public string Mensaje { get; set; } = string.Empty;
    public DateTime FechaIntentoUtc { get; set; }
}

public class EnvioCorreoDto
{
    public int Id { get; set; }
    public string? UsuarioId { get; set; }
    public string Destinatario { get; set; } = string.Empty;
    public string TipoNotificacion { get; set; } = string.Empty;
    public string Asunto { get; set; } = string.Empty;
    public string Estado { get; set; } = string.Empty;
    public string? MensajeError { get; set; }
    public DateTime FechaIntentoUtc { get; set; }
}
