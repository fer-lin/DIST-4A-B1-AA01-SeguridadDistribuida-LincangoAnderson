using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace Auth.Api.Models;

/// <summary>
/// Identidad almacenada exclusivamente en AuthDB mediante ASP.NET Core Identity.
/// </summary>
public class ApplicationUser : IdentityUser
{
    [Required]
    [MaxLength(150)]
    public string NombreCompleto { get; set; } = string.Empty;

    /// <summary>
    /// Controla si la cuenta está habilitada para iniciar sesión.
    /// Durante el registro distribuido inicia en false hasta confirmar la creación del perfil en Usuarios.Api.
    /// </summary>
    public bool EstaActivo { get; set; } = true;

    /// <summary>
    /// Identificador estable del proveedor Google OpenID Connect (claim 'sub').
    /// Permite vincular la identidad externa sin depender únicamente del correo.
    /// </summary>
    [MaxLength(200)]
    public string? GoogleSubject { get; set; }

    public DateTime FechaCreacionUtc { get; set; } = DateTime.UtcNow;
    public DateTime? FechaActualizacionUtc { get; set; }
}
