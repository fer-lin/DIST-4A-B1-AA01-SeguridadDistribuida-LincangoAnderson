using System.Net.Http.Json;
using Usuarios.Api.DTOs;
using Usuarios.Api.Security;

namespace Usuarios.Api.Services;

public class NotificacionesClient : INotificacionesClient
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<NotificacionesClient> _logger;

    public NotificacionesClient(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<NotificacionesClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<bool> NotificarCambioPerfilAsync(
        NotificarCambioPerfilRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("NotificacionesApi");
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, "api/internal/notificaciones/perfil-actualizado")
            {
                Content = JsonContent.Create(request)
            };

            var apiKey = _configuration["InternalServices:ApiKey"];
            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                httpRequest.Headers.Add(InternalApiKeyAttribute.HeaderName, apiKey);
            }

            using var response = await client.SendAsync(httpRequest, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Notificaciones.Api respondió {StatusCode} al avisar modificación de perfil de {UsuarioId}.",
                    (int)response.StatusCode, request.UsuarioId);
                return false;
            }

            return true;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Timeout de HttpClient al contactar Notificaciones.Api para aviso de perfil de {UsuarioId}.",
                request.UsuarioId);
            return false;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning("No fue posible conectar con Notificaciones.Api ({ErrorType}) para aviso de perfil.",
                ex.GetType().Name);
            return false;
        }
    }
}
