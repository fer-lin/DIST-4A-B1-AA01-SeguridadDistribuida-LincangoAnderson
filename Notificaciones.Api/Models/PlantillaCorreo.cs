using System.ComponentModel.DataAnnotations;

namespace Notificaciones.Api.Models;

public class PlantillaCorreo
{
    public int Id { get; set; }

    [Required]
    [MaxLength(60)]
    public string Codigo { get; set; } = string.Empty;

    [Required]
    [MaxLength(200)]
    public string AsuntoPredeterminado { get; set; } = string.Empty;

    [Required]
    public string CuerpoHtml { get; set; } = string.Empty;

    public bool Activa { get; set; } = true;
}
