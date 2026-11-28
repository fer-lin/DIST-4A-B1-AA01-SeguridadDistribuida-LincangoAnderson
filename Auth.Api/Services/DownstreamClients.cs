using System.Net.Http.Json;
using Auth.Api.DTOs;

namespace Auth.Api.Services;

public enum DownstreamErrorKind
{
    None,
    HttpClientTimeout,
    ServiceUnavailable,
    HttpError
}

public sealed record DownstreamResult(
    bool Exito,
    DownstreamErrorKind TipoError = DownstreamErrorKind.None,
    int? StatusCodeRecibido = null,
    string? Detalle = null);

public interface IUsuariosApiClient
{
    Task<DownstreamResult> CrearPerfilAsync(
        CrearPerfilInternoDto request,
        string? simulateDelayHeader = null,
        CancellationToken cancellationToken = default);
}

public interface INotificacionesApiClient
{
    Task<DownstreamResult> EnviarBienvenidaAsync(
        EnviarBienvenidaInternoDto request,
        string? simulateDelayHeader = null,
        CancellationToken cancellationToken = default);

    Task<DownstreamResult> EnviarRecuperacionAsync(
        EnviarRecuperacionInternoDto request,
        string? simulateDelayHeader = null,
        CancellationToken cancellationToken = default);
}

public class UsuariosApiClient : IUsuariosApiClient
{
    private const string InternalApiKeyHeader = "X-Internal-Api-Key";
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _env;
    private readonly ILogger<UsuariosApiClient> _logger;

    public UsuariosApiClient(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        IHostEnvironment env,
        ILogger<UsuariosApiClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _env = env;
        _logger = logger;
    }

    public async Task<DownstreamResult> CrearPerfilAsync(
        CrearPerfilInternoDto request,
        string? simulateDelayHeader = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("UsuariosApi");
            using var message = new HttpRequestMessage(HttpMethod.Post, "api/internal/perfiles")
            {
                Content = JsonContent.Create(request)
            };

            AgregarCabecerasInternas(message, simulateDelayHeader);

            using var response = await client.SendAsync(message, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return new DownstreamResult(true);
            }

            _logger.LogWarning("Usuarios.Api devolvió código HTTP {StatusCode} al crear perfil para UsuarioId {UsuarioId}.",
                (int)response.StatusCode, request.UsuarioId);

            return new DownstreamResult(
                false,
                DownstreamErrorKind.HttpError,
                (int)response.StatusCode,
                "Usuarios.Api rechazó la creación del perfil.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Se distingue explícitamente la cancelación por HttpClient.Timeout de un 504 de gateway/proxy.
            _logger.LogError(
                "Excepción TaskCanceledException por vencimiento de HttpClient.Timeout al invocar Usuarios.Api para UsuarioId {UsuarioId}.",
                request.UsuarioId);

            return new DownstreamResult(
                false,
                DownstreamErrorKind.HttpClientTimeout,
                null,
                "Tiempo de espera del cliente HTTP agotado al comunicarse con Usuarios.Api.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(
                "Error de conectividad HttpRequestException al invocar Usuarios.Api ({ErrorType}) para UsuarioId {UsuarioId}.",
                ex.GetType().Name, request.UsuarioId);

            return new DownstreamResult(
                false,
                DownstreamErrorKind.ServiceUnavailable,
                null,
                "No fue posible conectar con el microservicio Usuarios.Api.");
        }
    }

    private void AgregarCabecerasInternas(HttpRequestMessage message, string? simulateDelayHeader)
    {
        var apiKey = _configuration["InternalServices:ApiKey"];
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            message.Headers.Add(InternalApiKeyHeader, apiKey);
        }

        if (_env.IsDevelopment() && !string.IsNullOrWhiteSpace(simulateDelayHeader))
        {
            message.Headers.Add("X-Simulate-Delay-Ms", simulateDelayHeader);
        }
    }
}

public class NotificacionesApiClient : INotificacionesApiClient
{
    private const string InternalApiKeyHeader = "X-Internal-Api-Key";
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _env;
    private readonly ILogger<NotificacionesApiClient> _logger;

    public NotificacionesApiClient(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        IHostEnvironment env,
        ILogger<NotificacionesApiClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _env = env;
        _logger = logger;
    }

    public Task<DownstreamResult> EnviarBienvenidaAsync(
        EnviarBienvenidaInternoDto request,
        string? simulateDelayHeader = null,
        CancellationToken cancellationToken = default)
    {
        return EnviarAsync("api/internal/notificaciones/bienvenida", request, request.UsuarioId, "Bienvenida", simulateDelayHeader, cancellationToken);
    }

    public Task<DownstreamResult> EnviarRecuperacionAsync(
        EnviarRecuperacionInternoDto request,
        string? simulateDelayHeader = null,
        CancellationToken cancellationToken = default)
    {
        // Por seguridad, nunca se registra en logs el enlace ni el token contenido en request.
        return EnviarAsync("api/internal/notificaciones/recuperacion", request, request.UsuarioId, "RecuperacionContrasena", simulateDelayHeader, cancellationToken);
    }

    private async Task<DownstreamResult> EnviarAsync<T>(
        string endpoint,
        T payload,
        string usuarioId,
        string tipoOperacion,
        string? simulateDelayHeader,
        CancellationToken cancellationToken)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("NotificacionesApi");
            using var message = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = JsonContent.Create(payload)
            };

            var apiKey = _configuration["InternalServices:ApiKey"];
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                message.Headers.Add(InternalApiKeyHeader, apiKey);
            }

            if (_env.IsDevelopment() && !string.IsNullOrWhiteSpace(simulateDelayHeader))
            {
                message.Headers.Add("X-Simulate-Delay-Ms", simulateDelayHeader);
            }

            using var response = await client.SendAsync(message, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return new DownstreamResult(true);
            }

            _logger.LogWarning(
                "Notificaciones.Api respondió HTTP {StatusCode} en operación {Operacion} para UsuarioId {UsuarioId}.",
                (int)response.StatusCode, tipoOperacion, usuarioId);

            return new DownstreamResult(
                false,
                DownstreamErrorKind.HttpError,
                (int)response.StatusCode,
                "El servicio de notificaciones no pudo completar el envío.");
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(
                "Excepción TaskCanceledException por vencimiento de HttpClient.Timeout al invocar Notificaciones.Api en {Operacion}.",
                tipoOperacion);

            return new DownstreamResult(
                false,
                DownstreamErrorKind.HttpClientTimeout,
                null,
                "Tiempo de espera del cliente HTTP agotado al contactar Notificaciones.Api.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(
                "Error de conectividad HttpRequestException al invocar Notificaciones.Api ({ErrorType}) en {Operacion}.",
                ex.GetType().Name, tipoOperacion);

            return new DownstreamResult(
                false,
                DownstreamErrorKind.ServiceUnavailable,
                null,
                "El servicio de notificaciones no está disponible temporalmente.");
        }
    }
}
