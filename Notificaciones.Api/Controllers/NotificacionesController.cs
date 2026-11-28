using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Notificaciones.Api.Data;
using Notificaciones.Api.DTOs;
using Notificaciones.Api.Models;
using Notificaciones.Api.Security;
using Notificaciones.Api.Services;

namespace Notificaciones.Api.Controllers;

[ApiController]
public class NotificacionesController : ControllerBase
{
    private readonly NotificacionesDbContext _db;
    private readonly IEmailSenderService _emailSender;
    private readonly IHostEnvironment _env;
    private readonly ILogger<NotificacionesController> _logger;

    public NotificacionesController(
        NotificacionesDbContext db,
        IEmailSenderService emailSender,
        IHostEnvironment env,
        ILogger<NotificacionesController> logger)
    {
        _db = db;
        _emailSender = emailSender;
        _env = env;
        _logger = logger;
    }

    [HttpGet("api/notificaciones/health")]
    [AllowAnonymous]
    public IActionResult Health() => Ok(new { servicio = "Notificaciones.Api", estado = "Activo", fechaUtc = DateTime.UtcNow });

    /// <summary>
    /// Endpoint interno llamado por Auth.Api tras completar un registro válido.
    /// </summary>
    [HttpPost("api/internal/notificaciones/bienvenida")]
    [InternalApiKey]
    public async Task<ActionResult<NotificacionResponse>> EnviarBienvenida(
        [FromBody] EnviarBienvenidaRequest request,
        CancellationToken cancellationToken)
    {
        await AplicarLatenciaSimuladaEnDesarrolloAsync(cancellationToken);

        var plantilla = await _db.Plantillas
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Codigo == "BIENVENIDA" && p.Activa, cancellationToken);

        var asunto = plantilla?.AsuntoPredeterminado ?? "Bienvenido al Sistema Comercial Distribuido";
        var nombreSeguro = WebUtility.HtmlEncode(request.NombreCompleto);
        var cuerpoHtml = (plantilla?.CuerpoHtml ?? "<h2>¡Hola {{Nombre}}!</h2><p>Tu cuenta ha sido creada exitosamente.</p>")
            .Replace("{{Nombre}}", nombreSeguro);

        return await EjecutarYRegistrarEnvioAsync(
            request.UsuarioId,
            request.Correo,
            "Bienvenida",
            asunto,
            cuerpoHtml,
            cancellationToken);
    }

    /// <summary>
    /// Endpoint interno llamado por Auth.Api para enviar un enlace real de recuperación de contraseña.
    /// Nunca persiste ni registra en logs el token o enlace de recuperación.
    /// </summary>
    [HttpPost("api/internal/notificaciones/recuperacion")]
    [InternalApiKey]
    public async Task<ActionResult<NotificacionResponse>> EnviarRecuperacion(
        [FromBody] EnviarRecuperacionRequest request,
        CancellationToken cancellationToken)
    {
        await AplicarLatenciaSimuladaEnDesarrolloAsync(cancellationToken);

        var plantilla = await _db.Plantillas
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Codigo == "RECUPERACION" && p.Activa, cancellationToken);

        var asunto = plantilla?.AsuntoPredeterminado ?? "Recuperación de contraseña - Sistema Comercial";
        var nombreSeguro = WebUtility.HtmlEncode(request.NombreCompleto);
        var enlaceSeguro = WebUtility.HtmlEncode(request.EnlaceRecuperacion);

        var cuerpoHtml = (plantilla?.CuerpoHtml
            ?? "<h2>Recuperación de contraseña</h2><p>Hola {{Nombre}}, usa este enlace temporal: <a href=\"{{Enlace}}\">Restablecer contraseña</a></p>")
            .Replace("{{Nombre}}", nombreSeguro)
            .Replace("{{Enlace}}", enlaceSeguro);

        return await EjecutarYRegistrarEnvioAsync(
            request.UsuarioId,
            request.Correo,
            "RecuperacionContrasena",
            asunto,
            cuerpoHtml,
            cancellationToken);
    }

    /// <summary>
    /// Endpoint interno opcional llamado por Usuarios.Api cuando el usuario actualiza su perfil.
    /// </summary>
    [HttpPost("api/internal/notificaciones/perfil-actualizado")]
    [InternalApiKey]
    public async Task<ActionResult<NotificacionResponse>> EnviarCambioPerfil(
        [FromBody] EnviarCambioPerfilRequest request,
        CancellationToken cancellationToken)
    {
        await AplicarLatenciaSimuladaEnDesarrolloAsync(cancellationToken);

        var plantilla = await _db.Plantillas
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Codigo == "PERFIL_ACTUALIZADO" && p.Activa, cancellationToken);

        var asunto = plantilla?.AsuntoPredeterminado ?? "Aviso de modificación de perfil";
        var nombreSeguro = WebUtility.HtmlEncode(request.NombreCompleto);
        var detalleSeguro = WebUtility.HtmlEncode(request.CamposModificados);
        var fecha = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");

        var cuerpoHtml = (plantilla?.CuerpoHtml
            ?? "<h2>Perfil actualizado</h2><p>Hola {{Nombre}}, tu perfil fue modificado el {{Fecha}} UTC ({{Detalle}}).</p>")
            .Replace("{{Nombre}}", nombreSeguro)
            .Replace("{{Fecha}}", fecha)
            .Replace("{{Detalle}}", detalleSeguro);

        return await EjecutarYRegistrarEnvioAsync(
            request.UsuarioId,
            request.Correo,
            "PerfilActualizado",
            asunto,
            cuerpoHtml,
            cancellationToken);
    }

    /// <summary>
    /// Permite únicamente al rol Administrador consultar la bitácora de envíos (sin tokens ni secretos).
    /// </summary>
    [HttpGet("api/notificaciones/envios")]
    [Authorize(Roles = "Administrador")]
    public async Task<ActionResult<IEnumerable<EnvioCorreoDto>>> ListarEnvios(
        [FromQuery] int limite = 50,
        CancellationToken cancellationToken = default)
    {
        var cantidad = Math.Clamp(limite, 1, 200);
        var envios = await _db.EnviosCorreo
            .AsNoTracking()
            .OrderByDescending(e => e.FechaIntentoUtc)
            .Take(cantidad)
            .Select(e => new EnvioCorreoDto
            {
                Id = e.Id,
                UsuarioId = e.UsuarioId,
                Destinatario = e.Destinatario,
                TipoNotificacion = e.TipoNotificacion,
                Asunto = e.Asunto,
                Estado = e.Estado,
                MensajeError = e.MensajeError,
                FechaIntentoUtc = e.FechaIntentoUtc
            })
            .ToListAsync(cancellationToken);

        return Ok(envios);
    }

    private async Task<ActionResult<NotificacionResponse>> EjecutarYRegistrarEnvioAsync(
        string usuarioId,
        string destinatario,
        string tipoNotificacion,
        string asunto,
        string cuerpoHtml,
        CancellationToken cancellationToken)
    {
        var (exito, errorSanitizado) = await _emailSender.EnviarCorreoHtmlAsync(
            destinatario,
            asunto,
            cuerpoHtml,
            cancellationToken);

        var registro = new EnvioCorreo
        {
            UsuarioId = usuarioId,
            Destinatario = destinatario,
            TipoNotificacion = tipoNotificacion,
            Asunto = asunto,
            Estado = exito ? "Enviado" : "Fallido",
            MensajeError = errorSanitizado,
            FechaIntentoUtc = DateTime.UtcNow
        };

        _db.EnviosCorreo.Add(registro);
        await _db.SaveChangesAsync(cancellationToken);

        var response = new NotificacionResponse
        {
            EnvioId = registro.Id,
            Enviado = exito,
            Estado = registro.Estado,
            Mensaje = exito
                ? "Notificación enviada y registrada correctamente."
                : "No se pudo entregar el correo electrónico. El intento fallido fue registrado.",
            FechaIntentoUtc = registro.FechaIntentoUtc
        };

        if (!exito)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, response);
        }

        return Ok(response);
    }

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
