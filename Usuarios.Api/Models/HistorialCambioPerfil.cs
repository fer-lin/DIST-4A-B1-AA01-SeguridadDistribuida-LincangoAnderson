using System.ComponentModel.DataAnnotations;

namespace Usuarios.Api.Models;

public class HistorialCambioPerfil
{
    public int Id { get; set; }

    public int PerfilUsuarioId { get; set; }
    public PerfilUsuario PerfilUsuario { get; set; } = null!;

    [Required]
    [MaxLength(100)]
    public string UsuarioId { get; set; } = string.Empty;

    [Required]
    [MaxLength(100)]
    public string ModificadoPorUsuarioId { get; set; } = string.Empty;

    [Required]
    [MaxLength(500)]
    public string CamposModificados { get; set; } = string.Empty;

    public DateTime FechaCambioUtc { get; set; } = DateTime.UtcNow;
}
