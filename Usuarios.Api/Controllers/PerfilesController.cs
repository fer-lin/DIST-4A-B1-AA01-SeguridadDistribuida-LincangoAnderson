using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Usuarios.Api.Data;
using Usuarios.Api.DTOs;
using Usuarios.Api.Models;
using Usuarios.Api.Security;
using Usuarios.Api.Services;

namespace Usuarios.Api.Controllers;

[ApiController]
public class PerfilesController : ControllerBase
{
    private readonly UsuariosDbContext _db;
    private readonly INotificacionesClient _notificacionesClient;
    private readonly IHostEnvironment _env;
    private readonly ILogger<PerfilesController> _logger;

    public PerfilesController(
        UsuariosDbContext db,
        INotificacionesClient notificacionesClient,
        IHostEnvironment env,
        ILogger<PerfilesController> logger)
    {
        _db = db;
        _notificacionesClient = notificacionesClient;
        _env = env;
        _logger = logger;
    }

    [HttpGet("api/perfiles/health")]
    [AllowAnonymous]
    public IActionResult Health() => Ok(new { servicio = "Usuarios.Api", estado = "Activo", fechaUtc = DateTime.UtcNow });

    /// <summary>
    /// Endpoint interno consumido por Auth.Api durante el registro local o primer acceso con Google.
    /// </summary>
    [HttpPost("api/internal/perfiles")]
    [InternalApiKey]
    public async Task<ActionResult<PerfilResponse>> CrearPerfilInterno(
        [FromBody] CrearPerfilInternoRequest request,
        CancellationToken cancellationToken)
    {
        await AplicarLatenciaSimuladaEnDesarrolloAsync(cancellationToken);

        var existente = await _db.Perfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UsuarioId == request.UsuarioId || p.Correo == request.Correo.Trim().ToLowerInvariant(), cancellationToken);

        if (existente is not null)
        {
            return Conflict(new { mensaje = "Ya existe un perfil registrado para este usuario o correo." });
        }

        var perfil = new PerfilUsuario
        {
            UsuarioId = request.UsuarioId.Trim(),
            NombreCompleto = request.NombreCompleto.Trim(),
            Correo = request.Correo.Trim().ToLowerInvariant(),
            Telefono = request.Telefono?.Trim(),
            Direccion = request.Direccion?.Trim(),
            Ciudad = request.Ciudad?.Trim(),
            FechaCreacionUtc = DateTime.UtcNow
        };

        _db.Perfiles.Add(perfil);
        await _db.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(nameof(ObtenerPerfilPorUsuarioId), new { usuarioId = perfil.UsuarioId }, MapToResponse(perfil));
    }

    /// <summary>
    /// Devuelve el perfil del usuario autenticado extraído desde el JWT.
    /// </summary>
    [HttpGet("api/perfiles/mio")]
    [Authorize]
    public async Task<ActionResult<PerfilResponse>> ObtenerMiPerfil(CancellationToken cancellationToken)
    {
        var usuarioId = ObtenerUsuarioIdActual();
        if (string.IsNullOrWhiteSpace(usuarioId))
        {
            return Unauthorized(new { mensaje = "Token inválido: no contiene identificador de usuario." });
        }

        var perfil = await _db.Perfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UsuarioId == usuarioId, cancellationToken);

        if (perfil is null)
        {
            return NotFound(new { mensaje = "No se encontró un perfil asociado al usuario autenticado." });
        }

        return Ok(MapToResponse(perfil));
    }

    /// <summary>
    /// Permite al usuario autenticado modificar únicamente sus datos personales permitidos.
    /// </summary>
    [HttpPut("api/perfiles/mio")]
    [Authorize]
    public async Task<ActionResult<PerfilResponse>> ActualizarMiPerfil(
        [FromBody] ActualizarPerfilRequest request,
        CancellationToken cancellationToken)
    {
        var usuarioId = ObtenerUsuarioIdActual();
        if (string.IsNullOrWhiteSpace(usuarioId))
        {
            return Unauthorized(new { mensaje = "Token inválido: no contiene identificador de usuario." });
        }

        return await ActualizarPerfilInternoAsync(usuarioId, usuarioId, request, cancellationToken);
    }

    /// <summary>
    /// Consulta el perfil de un UsuarioId validando estrictamente propiedad del recurso o rol Administrador.
    /// </summary>
    [HttpGet("api/perfiles/{usuarioId}")]
    [Authorize]
    public async Task<ActionResult<PerfilResponse>> ObtenerPerfilPorUsuarioId(
        string usuarioId,
        CancellationToken cancellationToken)
    {
        var callerId = ObtenerUsuarioIdActual();
        var esAdmin = User.IsInRole("Administrador");

        if (!esAdmin && !string.Equals(callerId, usuarioId, StringComparison.OrdinalIgnoreCase))
        {
            return Forbid();
        }

        var perfil = await _db.Perfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.UsuarioId == usuarioId, cancellationToken);

        if (perfil is null)
        {
            return NotFound(new { mensaje = "Perfil no encontrado." });
        }

        return Ok(MapToResponse(perfil));
    }

    /// <summary>
    /// Modifica el perfil de un UsuarioId solo si el solicitante es propietario o Administrador.
    /// </summary>
    [HttpPut("api/perfiles/{usuarioId}")]
    [Authorize]
    public async Task<ActionResult<PerfilResponse>> ActualizarPerfilPorUsuarioId(
        string usuarioId,
        [FromBody] ActualizarPerfilRequest request,
        CancellationToken cancellationToken)
    {
        var callerId = ObtenerUsuarioIdActual();
        var esAdmin = User.IsInRole("Administrador");

        if (!esAdmin && !string.Equals(callerId, usuarioId, StringComparison.OrdinalIgnoreCase))
        {
            return Forbid();
        }

        return await ActualizarPerfilInternoAsync(usuarioId, callerId ?? usuarioId, request, cancellationToken);
    }

    /// <summary>
    /// Lista todos los perfiles registrados. Restringido exclusivamente al rol Administrador.
    /// </summary>
    [HttpGet("api/perfiles")]
    [Authorize(Roles = "Administrador")]
    public async Task<ActionResult<IEnumerable<PerfilResponse>>> ListarPerfiles(CancellationToken cancellationToken)
    {
        var perfiles = await _db.Perfiles
            .AsNoTracking()
            .OrderByDescending(p => p.FechaCreacionUtc)
            .Select(p => MapToResponse(p, null))
            .ToListAsync(cancellationToken);

        return Ok(perfiles);
    }

    /// <summary>
    /// Consulta el historial de cambios del perfil (solo propietario o Administrador).
    /// </summary>
    [HttpGet("api/perfiles/{usuarioId}/historial")]
    [Authorize]
    public async Task<ActionResult<IEnumerable<HistorialCambioDto>>> ObtenerHistorial(
        string usuarioId,
        CancellationToken cancellationToken)
    {
        var callerId = ObtenerUsuarioIdActual();
        var esAdmin = User.IsInRole("Administrador");

        if (!esAdmin && !string.Equals(callerId, usuarioId, StringComparison.OrdinalIgnoreCase))
        {
            return Forbid();
        }

        var historial = await _db.HistorialCambios
            .AsNoTracking()
            .Where(h => h.UsuarioId == usuarioId)
            .OrderByDescending(h => h.FechaCambioUtc)
            .Select(h => new HistorialCambioDto
            {
                Id = h.Id,
                UsuarioId = h.UsuarioId,
                ModificadoPorUsuarioId = h.ModificadoPorUsuarioId,
                CamposModificados = h.CamposModificados,
                FechaCambioUtc = h.FechaCambioUtc
            })
            .ToListAsync(cancellationToken);

        return Ok(historial);
    }

    private async Task<ActionResult<PerfilResponse>> ActualizarPerfilInternoAsync(
        string usuarioId,
        string modificadoPorId,
        ActualizarPerfilRequest request,
        CancellationToken cancellationToken)
    {
        var perfil = await _db.Perfiles
            .FirstOrDefaultAsync(p => p.UsuarioId == usuarioId, cancellationToken);

        if (perfil is null)
        {
            return NotFound(new { mensaje = "Perfil no encontrado." });
        }

        var cambios = new List<string>();
        var nuevoNombre = request.NombreCompleto.Trim();
        var nuevoTelefono = request.Telefono?.Trim();
        var nuevaDireccion = request.Direccion?.Trim();
        var nuevaCiudad = request.Ciudad?.Trim();

        if (!string.Equals(perfil.NombreCompleto, nuevoNombre, StringComparison.Ordinal))
        {
            perfil.NombreCompleto = nuevoNombre;
            cambios.Add("NombreCompleto");
        }
        if (!string.Equals(perfil.Telefono, nuevoTelefono, StringComparison.Ordinal))
        {
            perfil.Telefono = nuevoTelefono;
            cambios.Add("Telefono");
        }
        if (!string.Equals(perfil.Direccion, nuevaDireccion, StringComparison.Ordinal))
        {
            perfil.Direccion = nuevaDireccion;
            cambios.Add("Direccion");
        }
        if (!string.Equals(perfil.Ciudad, nuevaCiudad, StringComparison.Ordinal))
        {
            perfil.Ciudad = nuevaCiudad;
            cambios.Add("Ciudad");
        }

        perfil.FechaActualizacionUtc = DateTime.UtcNow;

        var resumenCambios = cambios.Count > 0 ? string.Join(", ", cambios) : "Sin cambios de valor";
        _db.HistorialCambios.Add(new HistorialCambioPerfil
        {
            PerfilUsuarioId = perfil.Id,
            UsuarioId = perfil.UsuarioId,
            ModificadoPorUsuarioId = modificadoPorId,
            CamposModificados = resumenCambios,
            FechaCambioUtc = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(cancellationToken);

        bool? notificacionEnviada = null;
        if (request.EnviarAvisoCorreo)
        {
            notificacionEnviada = await _notificacionesClient.NotificarCambioPerfilAsync(
                new NotificarCambioPerfilRequest
                {
                    UsuarioId = perfil.UsuarioId,
                    Correo = perfil.Correo,
                    NombreCompleto = perfil.NombreCompleto,
                    CamposModificados = resumenCambios
                },
                cancellationToken);
        }

        return Ok(MapToResponse(perfil, notificacionEnviada));
    }

    private string? ObtenerUsuarioIdActual()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier)
               ?? User.FindFirstValue("sub");
    }

    private static PerfilResponse MapToResponse(PerfilUsuario perfil, bool? notificacionEnviada = null) => new()
    {
        Id = perfil.Id,
        UsuarioId = perfil.UsuarioId,
        NombreCompleto = perfil.NombreCompleto,
        Correo = perfil.Correo,
        Telefono = perfil.Telefono,
        Direccion = perfil.Direccion,
        Ciudad = perfil.Ciudad,
        FechaCreacionUtc = perfil.FechaCreacionUtc,
        FechaActualizacionUtc = perfil.FechaActualizacionUtc,
        NotificacionEnviada = notificacionEnviada
    };

    /// <summary>
    /// Solo disponible en entorno Development para demostrar el caso de prueba 14 (Timeout de HttpClient).
    /// </summary>
    private async Task AplicarLatenciaSimuladaEnDesarrolloAsync(CancellationToken cancellationToken)
    {
        if (!_env.IsDevelopment())
            return;

        if (Request.Headers.TryGetValue("X-Simulate-Delay-Ms", out var delayHeader) &&
            int.TryParse(delayHeader.ToString(), out var delayMs) &&
            delayMs > 0)
        {
            var clamped = Math.Min(delayMs, 30000);
            _logger.LogWarning("Simulando latencia controlada de {DelayMs} ms en Development para prueba de Timeout.", clamped);
            try
            {
                await Task.Delay(clamped, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Solicitud cancelada por el cliente (Timeout de HttpClient) durante la latencia simulada.");
            }
        }
    }
}
