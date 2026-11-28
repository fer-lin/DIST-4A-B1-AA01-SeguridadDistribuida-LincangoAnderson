using System.ComponentModel.DataAnnotations;

namespace Auth.Api.DTOs;

public class RegistroRequest
{
    [Required(ErrorMessage = "El nombre completo es obligatorio.")]
    [StringLength(150, MinimumLength = 2)]
    public string NombreCompleto { get; set; } = string.Empty;

    [Required(ErrorMessage = "El correo electrónico es obligatorio.")]
    [EmailAddress(ErrorMessage = "El formato del correo electrónico no es válido.")]
    [MaxLength(256)]
    public string Correo { get; set; } = string.Empty;

    [Required(ErrorMessage = "La contraseña es obligatoria.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "La contraseña debe tener al menos 8 caracteres.")]
    public string Contrasena { get; set; } = string.Empty;

    [Required(ErrorMessage = "La confirmación de contraseña es obligatoria.")]
    [Compare(nameof(Contrasena), ErrorMessage = "La confirmación de contraseña no coincide.")]
    public string ConfirmarContrasena { get; set; } = string.Empty;

    [MaxLength(30)]
    public string? Telefono { get; set; }

    [MaxLength(250)]
    public string? Direccion { get; set; }

    [MaxLength(100)]
    public string? Ciudad { get; set; }
}

public class RegistroResponse
{
    public string UsuarioId { get; set; } = string.Empty;
    public string Correo { get; set; } = string.Empty;
    public string NombreCompleto { get; set; } = string.Empty;
    public string Rol { get; set; } = string.Empty;
    public bool PerfilCreado { get; set; }
    public bool NotificacionBienvenidaEnviada { get; set; }
    public string Mensaje { get; set; } = string.Empty;
}

public class LoginRequest
{
    [Required]
    [EmailAddress]
    public string Correo { get; set; } = string.Empty;

    [Required]
    public string Contrasena { get; set; } = string.Empty;
}

public class Login2FaRequest
{
    [Required]
    public string TokenTemporal2Fa { get; set; } = string.Empty;

    [Required]
    [MaxLength(30)]
    public string Codigo { get; set; } = string.Empty;

    public bool UsarCodigoRecuperacion { get; set; } = false;
}

public class AuthTokenResponse
{
    public bool Requiere2Fa { get; set; }
    public string? TokenTemporal2Fa { get; set; }
    public string? AccessToken { get; set; }
    public string TokenType { get; set; } = "Bearer";
    public DateTime? ExpiresAtUtc { get; set; }
    public string UsuarioId { get; set; } = string.Empty;
    public string Correo { get; set; } = string.Empty;
    public string NombreCompleto { get; set; } = string.Empty;
    public IList<string> Roles { get; set; } = new List<string>();
    public string ProveedorAutenticacion { get; set; } = "local";
    public string? Mensaje { get; set; }
}

public class ForgotPasswordRequest
{
    [Required]
    [EmailAddress]
    public string Correo { get; set; } = string.Empty;
}

public class ResetPasswordRequest
{
    [Required]
    [EmailAddress]
    public string Correo { get; set; } = string.Empty;

    [Required]
    public string Token { get; set; } = string.Empty;

    [Required]
    [StringLength(100, MinimumLength = 8)]
    public string NuevaContrasena { get; set; } = string.Empty;

    [Required]
    [Compare(nameof(NuevaContrasena), ErrorMessage = "La confirmación de contraseña no coincide.")]
    public string ConfirmarContrasena { get; set; } = string.Empty;
}

public class ChangePasswordRequest
{
    [Required]
    public string ContrasenaActual { get; set; } = string.Empty;

    [Required]
    [StringLength(100, MinimumLength = 8)]
    public string NuevaContrasena { get; set; } = string.Empty;

    [Required]
    [Compare(nameof(NuevaContrasena), ErrorMessage = "La confirmación de contraseña no coincide.")]
    public string ConfirmarContrasena { get; set; } = string.Empty;
}

public class GoogleIdTokenRequest
{
    [Required]
    public string IdToken { get; set; } = string.Empty;
}

public class TwoFactorSetupResponse
{
    public bool Habilitado { get; set; }
    public string ClaveManual { get; set; } = string.Empty;
    public string OtpAuthUri { get; set; } = string.Empty;
    public string Instrucciones { get; set; } = string.Empty;
}

public class TwoFactorEnableRequest
{
    [Required]
    [StringLength(10, MinimumLength = 6)]
    public string CodigoTotp { get; set; } = string.Empty;
}

public class TwoFactorEnableResponse
{
    public bool Habilitado { get; set; }
    public IEnumerable<string> CodigosRecuperacion { get; set; } = Array.Empty<string>();
    public string Mensaje { get; set; } = string.Empty;
}

public class TwoFactorDisableRequest
{
    [Required]
    public string CodigoTotp { get; set; } = string.Empty;
}

public class AdminUsuarioDto
{
    public string UsuarioId { get; set; } = string.Empty;
    public string Correo { get; set; } = string.Empty;
    public string NombreCompleto { get; set; } = string.Empty;
    public IList<string> Roles { get; set; } = new List<string>();
    public bool EstaActivo { get; set; }
    public bool GoogleVinculado { get; set; }
    public bool TwoFactorEnabled { get; set; }
    public DateTimeOffset? LockoutEnd { get; set; }
    public DateTime FechaCreacionUtc { get; set; }
}

public class CambiarRolRequest
{
    [Required]
    public string NuevoRol { get; set; } = string.Empty;
}

public class CambiarEstadoRequest
{
    public bool EstaActivo { get; set; }
}

// DTOs internos para comunicación HTTP con Usuarios.Api y Notificaciones.Api
public class CrearPerfilInternoDto
{
    public string UsuarioId { get; set; } = string.Empty;
    public string NombreCompleto { get; set; } = string.Empty;
    public string Correo { get; set; } = string.Empty;
    public string? Telefono { get; set; }
    public string? Direccion { get; set; }
    public string? Ciudad { get; set; }
}

public class EnviarBienvenidaInternoDto
{
    public string UsuarioId { get; set; } = string.Empty;
    public string Correo { get; set; } = string.Empty;
    public string NombreCompleto { get; set; } = string.Empty;
}

public class EnviarRecuperacionInternoDto
{
    public string UsuarioId { get; set; } = string.Empty;
    public string Correo { get; set; } = string.Empty;
    public string NombreCompleto { get; set; } = string.Empty;
    public string EnlaceRecuperacion { get; set; } = string.Empty;
}
