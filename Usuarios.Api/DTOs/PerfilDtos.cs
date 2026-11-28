using System.ComponentModel.DataAnnotations;

namespace Usuarios.Api.DTOs;

public class CrearPerfilInternoRequest
{
    [Required]
    [MaxLength(100)]
    public string UsuarioId { get; set; } = string.Empty;

    [Required]
    [StringLength(150, MinimumLength = 2)]
    public string NombreCompleto { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    [MaxLength(256)]
    public string Correo { get; set; } = string.Empty;

    [MaxLength(30)]
    public string? Telefono { get; set; }

    [MaxLength(250)]
    public string? Direccion { get; set; }

    [MaxLength(100)]
    public string? Ciudad { get; set; }
}

/// <summary>
/// Solo permite actualizar datos personales autorizados.
/// Nunca permite alterar UsuarioId, Correo ni roles.
/// </summary>
public class ActualizarPerfilRequest
{
    [Required]
    [StringLength(150, MinimumLength = 2)]
    public string NombreCompleto { get; set; } = string.Empty;

    [MaxLength(30)]
    public string? Telefono { get; set; }

    [MaxLength(250)]
    public string? Direccion { get; set; }

    [MaxLength(100)]
    public string? Ciudad { get; set; }

    public bool EnviarAvisoCorreo { get; set; } = false;
}

public class PerfilResponse
{
    public int Id { get; set; }
    public string UsuarioId { get; set; } = string.Empty;
    public string NombreCompleto { get; set; } = string.Empty;
    public string Correo { get; set; } = string.Empty;
    public string? Telefono { get; set; }
    public string? Direccion { get; set; }
    public string? Ciudad { get; set; }
    public DateTime FechaCreacionUtc { get; set; }
    public DateTime? FechaActualizacionUtc { get; set; }
    public bool? NotificacionEnviada { get; set; }
}

public class HistorialCambioDto
{
    public int Id { get; set; }
    public string UsuarioId { get; set; } = string.Empty;
    public string ModificadoPorUsuarioId { get; set; } = string.Empty;
    public string CamposModificados { get; set; } = string.Empty;
    public DateTime FechaCambioUtc { get; set; }
}

public class NotificarCambioPerfilRequest
{
    public string UsuarioId { get; set; } = string.Empty;
    public string Correo { get; set; } = string.Empty;
    public string NombreCompleto { get; set; } = string.Empty;
    public string CamposModificados { get; set; } = string.Empty;
}
