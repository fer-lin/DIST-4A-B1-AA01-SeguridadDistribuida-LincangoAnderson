using System.Text.Json;
using System.Text.Json.Serialization;
using Google.Apis.Auth;

namespace Auth.Api.Services;

public sealed record GoogleValidatedIdentity(
    string Subject,
    string Email,
    string FullName,
    bool EmailVerified);

public interface IGoogleOidcService
{
    string ConstruirUrlAutorizacion(string state, string nonce);
    Task<(bool Valido, GoogleValidatedIdentity? Identidad, string? Error)> IntercambiarCodigoYValidarAsync(
        string code,
        string expectedNonce,
        CancellationToken cancellationToken = default);

    Task<(bool Valido, GoogleValidatedIdentity? Identidad, string? Error)> ValidarIdTokenAsync(
        string idToken,
        string? expectedNonce = null);
}

public class GoogleOidcService : IGoogleOidcService
{
    private const string GoogleAuthEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
    private const string GoogleTokenPath = "token";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<GoogleOidcService> _logger;

    public GoogleOidcService(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<GoogleOidcService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
    }

    public string ConstruirUrlAutorizacion(string state, string nonce)
    {
        var clientId = _configuration["GoogleAuth:ClientId"];
        var redirectUri = _configuration["GoogleAuth:RedirectUri"];

        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(redirectUri))
        {
            throw new InvalidOperationException(
                "Debe configurar GoogleAuth:ClientId y GoogleAuth:RedirectUri en User Secrets.");
        }

        var query = new Dictionary<string, string>
        {
            ["client_id"] = clientId,
            ["redirect_uri"] = redirectUri,
            ["response_type"] = "code",
            ["scope"] = "openid email profile",
            ["state"] = state,
            ["nonce"] = nonce,
            ["prompt"] = "select_account"
        };

        var queryString = string.Join("&", query.Select(kv =>
            $"{Uri.EscapeDataString(kv.Key)}={Uri.EscapeDataString(kv.Value)}"));

        return $"{GoogleAuthEndpoint}?{queryString}";
    }

    public async Task<(bool Valido, GoogleValidatedIdentity? Identidad, string? Error)> IntercambiarCodigoYValidarAsync(
        string code,
        string expectedNonce,
        CancellationToken cancellationToken = default)
    {
        var clientId = _configuration["GoogleAuth:ClientId"];
        var clientSecret = _configuration["GoogleAuth:ClientSecret"];
        var redirectUri = _configuration["GoogleAuth:RedirectUri"];

        if (string.IsNullOrWhiteSpace(clientId) ||
            string.IsNullOrWhiteSpace(clientSecret) ||
            string.IsNullOrWhiteSpace(redirectUri))
        {
            return (false, null, "Credenciales OAuth de Google no configuradas en el servidor.");
        }

        try
        {
            var client = _httpClientFactory.CreateClient("GoogleOAuth");
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["code"] = code,
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret,
                ["redirect_uri"] = redirectUri,
                ["grant_type"] = "authorization_code"
            });

            using var response = await client.PostAsync(GoogleTokenPath, content, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Google Token Endpoint rechazó el código OAuth con HTTP {StatusCode}.", (int)response.StatusCode);
                return (false, null, "No se pudo validar el código de autorización con Google.");
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            var tokenResponse = JsonSerializer.Deserialize<GoogleTokenEndpointResponse>(json);

            if (tokenResponse is null || string.IsNullOrWhiteSpace(tokenResponse.IdToken))
            {
                return (false, null, "Google no devolvió un ID token válido.");
            }

            return await ValidarIdTokenAsync(tokenResponse.IdToken, expectedNonce);
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError("Timeout de HttpClient al intercambiar el código OAuth con Google.");
            return (false, null, "Tiempo de espera agotado al contactar el servidor de autenticación de Google.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError("Error de red al contactar Google OAuth ({ErrorType}).", ex.GetType().Name);
            return (false, null, "No fue posible comunicarse con los servidores de Google.");
        }
    }

    /// <summary>
    /// Valida criptográficamente el ID token de Google en el servidor:
    /// firma RSA (JWKS de Google), issuer, audience (ClientId), expiración, nonce y email_verified.
    /// </summary>
    public async Task<(bool Valido, GoogleValidatedIdentity? Identidad, string? Error)> ValidarIdTokenAsync(
        string idToken,
        string? expectedNonce = null)
    {
        var clientId = _configuration["GoogleAuth:ClientId"];
        if (string.IsNullOrWhiteSpace(clientId))
        {
            return (false, null, "GoogleAuth:ClientId no configurado en el servidor.");
        }

        if (string.IsNullOrWhiteSpace(idToken))
        {
            return (false, null, "El ID token de Google es obligatorio.");
        }

        try
        {
            var settings = new GoogleJsonWebSignature.ValidationSettings
            {
                Audience = new[] { clientId }
            };

            var payload = await GoogleJsonWebSignature.ValidateAsync(idToken, settings);

            if (payload.Issuer is not ("https://accounts.google.com" or "accounts.google.com"))
            {
                return (false, null, "Emisor (issuer) del token de Google inválido.");
            }

            if (!string.IsNullOrWhiteSpace(expectedNonce) &&
                !string.Equals(payload.Nonce, expectedNonce, StringComparison.Ordinal))
            {
                return (false, null, "Nonce de OpenID Connect inválido o manipulado.");
            }

            if (!payload.EmailVerified)
            {
                return (false, null, "La cuenta de Google no tiene un correo electrónico verificado.");
            }

            if (string.IsNullOrWhiteSpace(payload.Subject) || string.IsNullOrWhiteSpace(payload.Email))
            {
                return (false, null, "El token de Google no contiene los claims obligatorios (sub y email).");
            }

            var nombre = string.IsNullOrWhiteSpace(payload.Name)
                ? payload.Email.Split('@')[0]
                : payload.Name.Trim();

            return (true, new GoogleValidatedIdentity(
                payload.Subject,
                payload.Email.Trim().ToLowerInvariant(),
                nombre,
                payload.EmailVerified), null);
        }
        catch (InvalidJwtException)
        {
            _logger.LogWarning("Rechazo de ID token de Google inválido, vencido o con firma/audiencia incorrecta.");
            return (false, null, "El ID token de Google es inválido, ha expirado o no corresponde a esta aplicación.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Error validando ID token de Google: {ErrorType}.", ex.GetType().Name);
            return (false, null, "No se pudo verificar el token de Google.");
        }
    }

    private sealed class GoogleTokenEndpointResponse
    {
        [JsonPropertyName("id_token")]
        public string? IdToken { get; set; }

        [JsonPropertyName("access_token")]
        public string? AccessToken { get; set; }
    }
}
