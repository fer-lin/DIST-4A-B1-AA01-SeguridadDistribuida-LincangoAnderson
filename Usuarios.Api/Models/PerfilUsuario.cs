using System.ComponentModel.DataAnnotations;

namespace Usuarios.Api.Models;

/// <summary>
/// Perfil personal perteneciente exclusivamente a UsuariosDB.
/// Se vincula con AuthDB únicamente mediante el identificador compartido UsuarioId (sin FK entre bases).
/// </summary>
public class PerfilUsuario
{
    public int Id { get; set; }

    [Required]
    [MaxLength(100)]
    public string UsuarioId { get; set; } = string.Empty;

    [Required]
    [MaxLength(150)]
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

    public DateTime FechaCreacionUtc { get; set; } = DateTime.UtcNow;
    public DateTime? FechaActualizacionUtc { get; set; }

    public ICollection<HistorialCambioPerfil> HistorialCambios { get; set; } = new List<HistorialCambioPerfil>();
}
