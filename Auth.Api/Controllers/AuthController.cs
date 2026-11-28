using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using Auth.Api.Data;
using Auth.Api.DTOs;
using Auth.Api.Models;
using Auth.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Auth.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private const string GoogleStateCookie = "aa01_google_state";
    private const string GoogleNonceCookie = "aa01_google_nonce";

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly IUsuariosApiClient _usuariosApiClient;
    private readonly INotificacionesApiClient _notificacionesApiClient;
    private readonly IGoogleOidcService _googleOidcService;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        IJwtTokenService jwtTokenService,
        IUsuariosApiClient usuariosApiClient,
        INotificacionesApiClient notificacionesApiClient,
        IGoogleOidcService googleOidcService,
        IConfiguration configuration,
        ILogger<AuthController> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _jwtTokenService = jwtTokenService;
        _usuariosApiClient = usuariosApiClient;
        _notificacionesApiClient = notificacionesApiClient;
        _googleOidcService = googleOidcService;
        _configuration = configuration;
        _logger = logger;
    }

    [HttpGet("health")]
    [AllowAnonymous]
    public IActionResult Health() => Ok(new { servicio = "Auth.Api", estado = "Activo", fechaUtc = DateTime.UtcNow });

    // =========================================================================
    // 1. REGISTRO DISTRIBUIDO (Auth.Api -> Usuarios.Api -> Notificaciones.Api)
    // =========================================================================

    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<ActionResult<RegistroResponse>> Register(
        [FromBody] RegistroRequest request,
        CancellationToken cancellationToken)
    {
        var correoNormalizado = request.Correo.Trim().ToLowerInvariant();
        var existente = await _userManager.FindByEmailAsync(correoNormalizado);
        if (existente is not null)
        {
            return Conflict(new { mensaje = "Ya existe una cuenta registrada con este correo electrónico." });
        }

        // Paso 1: Crear identidad en estado pendiente (EstaActivo = false) hasta confirmar perfil en Usuarios.Api
        var user = new ApplicationUser
        {
            UserName = correoNormalizado,
            Email = correoNormalizado,
            NombreCompleto = request.NombreCompleto.Trim(),
            EstaActivo = false,
            FechaCreacionUtc = DateTime.UtcNow
        };

        var createResult = await _userManager.CreateAsync(user, request.Contrasena);
        if (!createResult.Succeeded)
        {
            return BadRequest(new
            {
                mensaje = "No se cumplieron las políticas de validación de contraseña o cuenta.",
                errores = createResult.Errors.Select(e => e.Description)
            });
        }

        await _userManager.AddToRoleAsync(user, AdminSeeder.RolCliente);

        // Paso 2: Invocar Usuarios.Api vía IHttpClientFactory para crear el perfil obligatorio en UsuariosDB
        var simulateDelay = Request.Headers["X-Simulate-Delay-Ms"].FirstOrDefault();
        var perfilResult = await _usuariosApiClient.CrearPerfilAsync(
            new CrearPerfilInternoDto
            {
                UsuarioId = user.Id,
                NombreCompleto = user.NombreCompleto,
                Correo = correoNormalizado,
                Telefono = request.Telefono,
                Direccion = request.Direccion,
                Ciudad = request.Ciudad
            },
            simulateDelay,
            cancellationToken);

        if (!perfilResult.Exito)
        {
            // Compensación documentada: eliminar la identidad incompleta en AuthDB para evitar cuentas activas inconsistentes
            await _userManager.DeleteAsync(user);
            _logger.LogWarning(
                "Compensación ejecutada en registro: identidad eliminada en AuthDB porque Usuarios.Api falló ({TipoError}).",
                perfilResult.TipoError);

            var (errorCode, mensaje) = perfilResult.TipoError switch
            {
                DownstreamErrorKind.HttpClientTimeout => (
                    "HTTP_CLIENT_TIMEOUT",
                    "Tiempo de espera del cliente HTTP agotado (TaskCanceledException) al crear el perfil en Usuarios.Api. El registro fue revertido para mantener consistencia."
                ),
                DownstreamErrorKind.ServiceUnavailable => (
                    "USUARIOS_API_UNAVAILABLE",
                    "El servicio de perfiles (Usuarios.Api) no está disponible. El registro fue revertido y la cuenta no quedó activa."
                ),
                _ => (
                    "USUARIOS_API_ERROR",
                    "No se pudo crear el perfil en Usuarios.Api. El registro fue revertido para evitar datos inconsistentes."
                )
            };

            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                mensaje,
                errorCode,
                compensacionEjecutada = true
            });
        }

        // Paso 3: Activar cuenta en AuthDB tras confirmar la persistencia del perfil
        user.EstaActivo = true;
        user.FechaActualizacionUtc = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);

        // Paso 4: Solicitar correo de bienvenida a Notificaciones.Api (si falla, no revierte el registro válido)
        var notifResult = await _notificacionesApiClient.EnviarBienvenidaAsync(
            new EnviarBienvenidaInternoDto
            {
                UsuarioId = user.Id,
                Correo = correoNormalizado,
                NombreCompleto = user.NombreCompleto
            },
            null,
            cancellationToken);

        return StatusCode(StatusCodes.Status201Created, new RegistroResponse
        {
            UsuarioId = user.Id,
            Correo = correoNormalizado,
            NombreCompleto = user.NombreCompleto,
            Rol = AdminSeeder.RolCliente,
            PerfilCreado = true,
            NotificacionBienvenidaEnviada = notifResult.Exito,
            Mensaje = notifResult.Exito
                ? "Registro completado exitosamente. Se envió correo de bienvenida."
                : "Registro completado exitosamente. El correo de bienvenida no pudo enviarse en este momento."
        });
    }

    // =========================================================================
    // 2. INICIO DE SESIÓN LOCAL + BLOQUEO POR INTENTOS FALLIDOS + SOPORTE 2FA
    // =========================================================================

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthTokenResponse>> Login([FromBody] LoginRequest request)
    {
        var correoNormalizado = request.Correo.Trim().ToLowerInvariant();
        var user = await _userManager.FindByEmailAsync(correoNormalizado);

        if (user is null)
        {
            return Unauthorized(new { mensaje = "Credenciales inválidas." });
        }

        if (await _userManager.IsLockedOutAsync(user))
        {
            return StatusCode(StatusCodes.Status423Locked, new
            {
                mensaje = "La cuenta se encuentra bloqueada temporalmente por múltiples intentos fallidos. Intente nuevamente más tarde.",
                bloqueadaHastaUtc = user.LockoutEnd
            });
        }

        var signInResult = await _signInManager.CheckPasswordSignInAsync(user, request.Contrasena, lockoutOnFailure: true);

        if (signInResult.IsLockedOut)
        {
            return StatusCode(StatusCodes.Status423Locked, new
            {
                mensaje = "La cuenta ha sido bloqueada temporalmente por exceder el máximo de intentos fallidos.",
                bloqueadaHastaUtc = user.LockoutEnd
            });
        }

        if (!signInResult.Succeeded)
        {
            return Unauthorized(new { mensaje = "Credenciales inválidas." });
        }

        if (!user.EstaActivo)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                mensaje = "La cuenta está deshabilitada. Contacte al administrador."
            });
        }

        var roles = await _userManager.GetRolesAsync(user);

        if (user.TwoFactorEnabled)
        {
            var tempToken = _jwtTokenService.GenerarTokenTemporal2Fa(user, "local");
            return Ok(new AuthTokenResponse
            {
                Requiere2Fa = true,
                TokenTemporal2Fa = tempToken,
                UsuarioId = user.Id,
                Correo = user.Email ?? correoNormalizado,
                NombreCompleto = user.NombreCompleto,
                Roles = roles,
                ProveedorAutenticacion = "local",
                Mensaje = "Autenticación de dos factores requerida. Ingrese su código TOTP o código de recuperación en /api/auth/login-2fa."
            });
        }

        var (token, expiresAt) = _jwtTokenService.GenerarTokenAcceso(user, roles, "local");
        return Ok(new AuthTokenResponse
        {
            Requiere2Fa = false,
            AccessToken = token,
            ExpiresAtUtc = expiresAt,
            UsuarioId = user.Id,
            Correo = user.Email ?? correoNormalizado,
            NombreCompleto = user.NombreCompleto,
            Roles = roles,
            ProveedorAutenticacion = "local",
            Mensaje = "Inicio de sesión exitoso."
        });
    }

    [HttpPost("login-2fa")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthTokenResponse>> Login2Fa([FromBody] Login2FaRequest request)
    {
        var (valido, usuarioId, proveedor) = _jwtTokenService.ValidarTokenTemporal2Fa(request.TokenTemporal2Fa);
        if (!valido || string.IsNullOrWhiteSpace(usuarioId))
        {
            return Unauthorized(new { mensaje = "El token temporal de verificación 2FA es inválido o ha expirado." });
        }

        var user = await _userManager.FindByIdAsync(usuarioId);
        if (user is null || !user.EstaActivo)
        {
            return Unauthorized(new { mensaje = "Cuenta no disponible." });
        }

        var codigoLimpio = request.Codigo.Replace(" ", string.Empty).Replace("-", string.Empty).Trim();
        bool codigoValido;

        if (request.UsarCodigoRecuperacion)
        {
            var redeemResult = await _userManager.RedeemTwoFactorRecoveryCodeAsync(user, request.Codigo.Trim());
            codigoValido = redeemResult.Succeeded;
        }
        else
        {
            codigoValido = await _userManager.VerifyTwoFactorTokenAsync(
                user,
                _userManager.Options.Tokens.AuthenticatorTokenProvider,
                codigoLimpio);
        }

        if (!codigoValido)
        {
            return Unauthorized(new { mensaje = "Código 2FA o código de recuperación inválido." });
        }

        var roles = await _userManager.GetRolesAsync(user);
        var (token, expiresAt) = _jwtTokenService.GenerarTokenAcceso(user, roles, proveedor ?? "local");

        return Ok(new AuthTokenResponse
        {
            Requiere2Fa = false,
            AccessToken = token,
            ExpiresAtUtc = expiresAt,
            UsuarioId = user.Id,
            Correo = user.Email ?? string.Empty,
            NombreCompleto = user.NombreCompleto,
            Roles = roles,
            ProveedorAutenticacion = proveedor ?? "local",
            Mensaje = "Verificación 2FA exitosa. JWT emitido."
        });
    }

    // =========================================================================
    // 3. AUTENTICACIÓN EXTERNA CON GOOGLE / OPENID CONNECT
    // =========================================================================

    /// <summary>
    /// Inicia el flujo real de Google OpenID Connect desde el navegador con scopes openid, email y profile.
    /// </summary>
    [HttpGet("google/login")]
    [AllowAnonymous]
    public IActionResult GoogleLogin()
    {
        try
        {
            var state = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
            var nonce = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

            var cookieOptions = new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                Expires = DateTimeOffset.UtcNow.AddMinutes(10)
            };

            Response.Cookies.Append(GoogleStateCookie, state, cookieOptions);
            Response.Cookies.Append(GoogleNonceCookie, nonce, cookieOptions);

            var authUrl = _googleOidcService.ConstruirUrlAutorizacion(state, nonce);
            return Redirect(authUrl);
        }
        catch (InvalidOperationException ex)
        {
            return StatusCode(StatusCodes.Status500InternalServerError, new { mensaje = ex.Message });
        }
    }

    /// <summary>
    /// Callback oficial de Google OpenID Connect. Valida state, intercambia code por id_token,
    /// verifica criptográficamente el ID token en servidor, vincula por 'sub' y emite JWT propio.
    /// </summary>
    [HttpGet("google/callback")]
    [AllowAnonymous]
    public async Task<IActionResult> GoogleCallback(
        [FromQuery] string? code,
        [FromQuery] string? state,
        [FromQuery] string? error,
        CancellationToken cancellationToken)
    {
        var savedState = Request.Cookies[GoogleStateCookie];
        var savedNonce = Request.Cookies[GoogleNonceCookie];
        Response.Cookies.Delete(GoogleStateCookie);
        Response.Cookies.Delete(GoogleNonceCookie);

        var prefersJson = Request.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase);

        if (!string.IsNullOrWhiteSpace(error))
        {
            return ResponderErrorGoogle(prefersJson, StatusCodes.Status401Unauthorized, $"Google rechazó o canceló la autenticación ({error}).");
        }

        if (string.IsNullOrWhiteSpace(code) ||
            string.IsNullOrWhiteSpace(state) ||
            string.IsNullOrWhiteSpace(savedState) ||
            string.IsNullOrWhiteSpace(savedNonce) ||
            !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(savedState), Encoding.UTF8.GetBytes(state)))
        {
            return ResponderErrorGoogle(prefersJson, StatusCodes.Status401Unauthorized, "Parámetros OAuth/state inválidos o expirados.");
        }

        var (valido, identidad, mensajeError) = await _googleOidcService.IntercambiarCodigoYValidarAsync(
            code,
            savedNonce,
            cancellationToken);

        if (!valido || identidad is null)
        {
            return ResponderErrorGoogle(prefersJson, StatusCodes.Status401Unauthorized, mensajeError ?? "Token de Google inválido.");
        }

        var (statusCode, authResponse, errorResolucion) = await ResolverIdentidadGoogleYGenerarJwtAsync(identidad, cancellationToken);
        if (statusCode != StatusCodes.Status200OK || authResponse is null)
        {
            return ResponderErrorGoogle(prefersJson, statusCode, errorResolucion ?? "No se pudo completar el acceso con Google.");
        }

        if (prefersJson)
        {
            return Ok(authResponse);
        }

        // Redirige a la interfaz mínima HTML pasando el JWT en fragmento URL (#) para no exponerlo en logs HTTP
        var frontendBase = (_configuration["Frontend:BaseUrl"] ?? "https://localhost:7001").TrimEnd('/');
        if (authResponse.Requiere2Fa)
        {
            return Redirect($"{frontendBase}/index.html#requires2fa=true&tempToken={Uri.EscapeDataString(authResponse.TokenTemporal2Fa ?? string.Empty)}");
        }

        var rolesJoined = string.Join(",", authResponse.Roles);
        return Redirect(
            $"{frontendBase}/index.html#google_jwt={Uri.EscapeDataString(authResponse.AccessToken ?? string.Empty)}" +
            $"&email={Uri.EscapeDataString(authResponse.Correo)}" +
            $"&name={Uri.EscapeDataString(authResponse.NombreCompleto)}" +
            $"&roles={Uri.EscapeDataString(rolesJoined)}" +
            $"&uid={Uri.EscapeDataString(authResponse.UsuarioId)}");
    }

    /// <summary>
    /// Valida directamente un Google ID token en servidor y emite el JWT propio de Auth.Api.
    /// Útil también para demostrar en Postman el rechazo de tokens Google inválidos o alterados (Caso 8).
    /// </summary>
    [HttpPost("google/token")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthTokenResponse>> LoginConGoogleIdToken(
        [FromBody] GoogleIdTokenRequest request,
        CancellationToken cancellationToken)
    {
        var (valido, identidad, error) = await _googleOidcService.ValidarIdTokenAsync(request.IdToken);
        if (!valido || identidad is null)
        {
            return Unauthorized(new { mensaje = error ?? "ID token de Google inválido." });
        }

        var (statusCode, authResponse, errorResolucion) = await ResolverIdentidadGoogleYGenerarJwtAsync(identidad, cancellationToken);
        if (statusCode != StatusCodes.Status200OK || authResponse is null)
        {
            return StatusCode(statusCode, new { mensaje = errorResolucion });
        }

        return Ok(authResponse);
    }

    /// <summary>
    /// Permite vincular de forma explícita y segura una cuenta de Google (sub) a un usuario local ya autenticado.
    /// </summary>
    [HttpPost("google/link")]
    [Authorize]
    public async Task<IActionResult> VincularGoogleACuentaActual([FromBody] GoogleIdTokenRequest request)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
            return Unauthorized();

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null || !user.EstaActivo)
            return Unauthorized();

        var (valido, identidad, error) = await _googleOidcService.ValidarIdTokenAsync(request.IdToken);
        if (!valido || identidad is null)
            return Unauthorized(new { mensaje = error ?? "ID token de Google inválido." });

        var otroUsuario = await _userManager.Users
            .FirstOrDefaultAsync(u => u.GoogleSubject == identidad.Subject && u.Id != user.Id);
        if (otroUsuario is not null)
        {
            return Conflict(new { mensaje = "Esta cuenta de Google ya está vinculada a otro usuario." });
        }

        user.GoogleSubject = identidad.Subject;
        user.FechaActualizacionUtc = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);

        var logins = await _userManager.GetLoginsAsync(user);
        if (!logins.Any(l => l.LoginProvider == "Google" && l.ProviderKey == identidad.Subject))
        {
            await _userManager.AddLoginAsync(user, new UserLoginInfo("Google", identidad.Subject, "Google"));
        }

        return Ok(new { mensaje = "Cuenta de Google vinculada de forma segura por identificador estable (sub)." });
    }

    // =========================================================================
    // 4. RECUPERACIÓN REAL DE CONTRASEÑA Y CAMBIO DE CONTRASEÑA
    // =========================================================================

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    public async Task<IActionResult> ForgotPassword(
        [FromBody] ForgotPasswordRequest request,
        CancellationToken cancellationToken)
    {
        const string respuestaGenerica =
            "Si el correo está registrado y activo, recibirás un enlace temporal para restablecer tu contraseña.";

        var correoNormalizado = request.Correo.Trim().ToLowerInvariant();
        var user = await _userManager.FindByEmailAsync(correoNormalizado);

        if (user is null || !user.EstaActivo)
        {
            return Ok(new { mensaje = respuestaGenerica });
        }

        // Generar token temporal de un solo uso mediante ASP.NET Core Identity
        var rawToken = await _userManager.GeneratePasswordResetTokenAsync(user);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(rawToken));

        var frontendBase = (_configuration["Frontend:BaseUrl"] ?? "https://localhost:7001").TrimEnd('/');
        var enlaceRecuperacion =
            $"{frontendBase}/reset-password.html?email={Uri.EscapeDataString(correoNormalizado)}&token={Uri.EscapeDataString(encodedToken)}";

        var simulateDelay = Request.Headers["X-Simulate-Delay-Ms"].FirstOrDefault();

        // Llamar a Notificaciones.Api vía IHttpClientFactory sin registrar ni devolver el token/enlace
        var notifResult = await _notificacionesApiClient.EnviarRecuperacionAsync(
            new EnviarRecuperacionInternoDto
            {
                UsuarioId = user.Id,
                Correo = correoNormalizado,
                NombreCompleto = user.NombreCompleto,
                EnlaceRecuperacion = enlaceRecuperacion
            },
            simulateDelay,
            cancellationToken);

        if (!notifResult.Exito)
        {
            var errorCode = notifResult.TipoError switch
            {
                DownstreamErrorKind.HttpClientTimeout => "HTTP_CLIENT_TIMEOUT",
                DownstreamErrorKind.ServiceUnavailable => "NOTIFICACIONES_API_UNAVAILABLE",
                _ => "NOTIFICACIONES_DELIVERY_FAILED"
            };

            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                mensaje = "No fue posible procesar el envío del correo de recuperación en este momento. Intenta nuevamente más tarde.",
                errorCode
            });
        }

        return Ok(new { mensaje = respuestaGenerica });
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequest request)
    {
        var correoNormalizado = request.Correo.Trim().ToLowerInvariant();
        var user = await _userManager.FindByEmailAsync(correoNormalizado);

        if (user is null || !user.EstaActivo)
        {
            return BadRequest(new { mensaje = "El token de restablecimiento es inválido, ha expirado o ya fue utilizado." });
        }

        string decodedToken;
        try
        {
            var tokenBytes = WebEncoders.Base64UrlDecode(request.Token.Trim());
            decodedToken = Encoding.UTF8.GetString(tokenBytes);
        }
        catch
        {
            return BadRequest(new { mensaje = "El token de restablecimiento tiene un formato inválido o fue alterado." });
        }

        // Identity valida vigencia, firma y SecurityStamp; al cambiar la contraseña rota el SecurityStamp impidiendo reutilización
        var resetResult = await _userManager.ResetPasswordAsync(user, decodedToken, request.NuevaContrasena);
        if (!resetResult.Succeeded)
        {
            return BadRequest(new
            {
                mensaje = "El token de restablecimiento es inválido, ha expirado o ya fue utilizado.",
                errores = resetResult.Errors.Select(e => e.Description)
            });
        }

        // Limpia cualquier bloqueo previo y actualiza timestamp
        await _userManager.SetLockoutEndDateAsync(user, null);
        await _userManager.ResetAccessFailedCountAsync(user);
        user.FechaActualizacionUtc = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);

        return Ok(new { mensaje = "Contraseña restablecida correctamente. Ya puedes iniciar sesión con tu nueva contraseña." });
    }

    /// <summary>
    /// Caso 16: Cambio de contraseña autenticada validando la contraseña actual.
    /// </summary>
    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
            return Unauthorized();

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null || !user.EstaActivo)
            return Unauthorized();

        var result = await _userManager.ChangePasswordAsync(user, request.ContrasenaActual, request.NuevaContrasena);
        if (!result.Succeeded)
        {
            return BadRequest(new
            {
                mensaje = "No se pudo cambiar la contraseña. Verifica que la contraseña actual sea correcta y que la nueva cumpla las políticas.",
                errores = result.Errors.Select(e => e.Description)
            });
        }

        user.FechaActualizacionUtc = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);

        return Ok(new { mensaje = "Contraseña actualizada correctamente." });
    }

    // =========================================================================
    // 5. AUTENTICACIÓN DE DOS FACTORES 2FA (TOTP - FUNCIONALIDAD COMPLEMENTARIA)
    // =========================================================================

    [HttpGet("2fa/status")]
    [Authorize]
    public async Task<IActionResult> GetTwoFactorStatus()
    {
        var user = await ObtenerUsuarioActualAsync();
        if (user is null) return Unauthorized();

        var recoveryCount = await _userManager.CountRecoveryCodesAsync(user);
        return Ok(new
        {
            habilitado = user.TwoFactorEnabled,
            codigosRecuperacionRestantes = recoveryCount
        });
    }

    [HttpPost("2fa/setup")]
    [Authorize]
    public async Task<ActionResult<TwoFactorSetupResponse>> SetupTwoFactor()
    {
        var user = await ObtenerUsuarioActualAsync();
        if (user is null) return Unauthorized();

        var key = await _userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrWhiteSpace(key))
        {
            await _userManager.ResetAuthenticatorKeyAsync(user);
            key = await _userManager.GetAuthenticatorKeyAsync(user);
        }

        var email = user.Email ?? user.UserName ?? "usuario";
        var issuer = "SistemaComercial-AA01";
        var otpAuthUri = $"otpauth://totp/{UrlEncoder.Default.Encode(issuer)}:{UrlEncoder.Default.Encode(email)}?secret={key}&issuer={UrlEncoder.Default.Encode(issuer)}&digits=6";

        return Ok(new TwoFactorSetupResponse
        {
            Habilitado = user.TwoFactorEnabled,
            ClaveManual = FormatearClaveManual(key!),
            OtpAuthUri = otpAuthUri,
            Instrucciones = "Escanea el código QR o ingresa la clave manual en Google Authenticator o Microsoft Authenticator, luego confirma con /api/auth/2fa/enable."
        });
    }

    [HttpPost("2fa/enable")]
    [Authorize]
    public async Task<ActionResult<TwoFactorEnableResponse>> EnableTwoFactor([FromBody] TwoFactorEnableRequest request)
    {
        var user = await ObtenerUsuarioActualAsync();
        if (user is null) return Unauthorized();

        var codigo = request.CodigoTotp.Replace(" ", string.Empty).Replace("-", string.Empty).Trim();
        var valido = await _userManager.VerifyTwoFactorTokenAsync(
            user,
            _userManager.Options.Tokens.AuthenticatorTokenProvider,
            codigo);

        if (!valido)
        {
            return BadRequest(new { mensaje = "El código TOTP ingresado no es válido." });
        }

        await _userManager.SetTwoFactorEnabledAsync(user, true);
        var recoveryCodes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10) ?? Array.Empty<string>();

        return Ok(new TwoFactorEnableResponse
        {
            Habilitado = true,
            CodigosRecuperacion = recoveryCodes,
            Mensaje = "2FA (TOTP) activado correctamente. Guarda estos códigos de recuperación de un solo uso en un lugar seguro."
        });
    }

    [HttpPost("2fa/disable")]
    [Authorize]
    public async Task<IActionResult> DisableTwoFactor([FromBody] TwoFactorDisableRequest request)
    {
        var user = await ObtenerUsuarioActualAsync();
        if (user is null) return Unauthorized();

        if (!user.TwoFactorEnabled)
        {
            return BadRequest(new { mensaje = "La autenticación 2FA ya se encuentra desactivada." });
        }

        var codigo = request.CodigoTotp.Replace(" ", string.Empty).Replace("-", string.Empty).Trim();
        var valido = await _userManager.VerifyTwoFactorTokenAsync(
            user,
            _userManager.Options.Tokens.AuthenticatorTokenProvider,
            codigo);

        if (!valido)
        {
            return BadRequest(new { mensaje = "Código TOTP inválido. No se desactivó 2FA." });
        }

        await _userManager.SetTwoFactorEnabledAsync(user, false);
        await _userManager.ResetAuthenticatorKeyAsync(user);

        return Ok(new { mensaje = "Autenticación 2FA desactivada y clave TOTP reiniciada." });
    }

    // =========================================================================
    // MÉTODOS AUXILIARES PRIVADOS
    // =========================================================================

    private async Task<(int StatusCode, AuthTokenResponse? Response, string? Error)> ResolverIdentidadGoogleYGenerarJwtAsync(
        GoogleValidatedIdentity identidad,
        CancellationToken cancellationToken)
    {
        // 1. Buscar primero por identificador estable del proveedor (sub)
        var user = await _userManager.Users
            .FirstOrDefaultAsync(u => u.GoogleSubject == identidad.Subject, cancellationToken);

        if (user is null)
        {
            // 2. Verificar si existe una cuenta local preexistente con el mismo correo:
            // Por seguridad (Sección 6), NO se vincula automáticamente sin procedimiento seguro previo.
            var cuentaLocalConMismoCorreo = await _userManager.FindByEmailAsync(identidad.Email);
            if (cuentaLocalConMismoCorreo is not null)
            {
                return (
                    StatusCodes.Status409Conflict,
                    null,
                    "Ya existe una cuenta local registrada con este correo. Por seguridad, inicia sesión con tu contraseña local y vincula Google explícitamente desde /api/auth/google/link."
                );
            }

            // 3. Crear nuevo usuario con rol Cliente por defecto (nunca Administrador desde Google)
            user = new ApplicationUser
            {
                UserName = identidad.Email,
                Email = identidad.Email,
                EmailConfirmed = true,
                NombreCompleto = identidad.FullName,
                GoogleSubject = identidad.Subject,
                EstaActivo = false,
                FechaCreacionUtc = DateTime.UtcNow
            };

            var createResult = await _userManager.CreateAsync(user);
            if (!createResult.Succeeded)
            {
                return (StatusCodes.Status500InternalServerError, null, "No se pudo crear la cuenta vinculada a Google.");
            }

            await _userManager.AddToRoleAsync(user, AdminSeeder.RolCliente);
            await _userManager.AddLoginAsync(user, new UserLoginInfo("Google", identidad.Subject, "Google"));

            // 4. Crear perfil obligatorio en Usuarios.Api con compensación si falla
            var perfilResult = await _usuariosApiClient.CrearPerfilAsync(
                new CrearPerfilInternoDto
                {
                    UsuarioId = user.Id,
                    NombreCompleto = user.NombreCompleto,
                    Correo = identidad.Email
                },
                null,
                cancellationToken);

            if (!perfilResult.Exito)
            {
                await _userManager.DeleteAsync(user);
                return (
                    StatusCodes.Status503ServiceUnavailable,
                    null,
                    "No se pudo crear el perfil en Usuarios.Api durante el alta con Google. Se revirtió la cuenta para evitar inconsistencias."
                );
            }

            user.EstaActivo = true;
            user.FechaActualizacionUtc = DateTime.UtcNow;
            await _userManager.UpdateAsync(user);
        }

        if (!user.EstaActivo)
        {
            return (StatusCodes.Status403Forbidden, null, "La cuenta asociada está deshabilitada.");
        }

        var roles = await _userManager.GetRolesAsync(user);

        if (user.TwoFactorEnabled)
        {
            var tempToken = _jwtTokenService.GenerarTokenTemporal2Fa(user, "google");
            return (StatusCodes.Status200OK, new AuthTokenResponse
            {
                Requiere2Fa = true,
                TokenTemporal2Fa = tempToken,
                UsuarioId = user.Id,
                Correo = user.Email ?? identidad.Email,
                NombreCompleto = user.NombreCompleto,
                Roles = roles,
                ProveedorAutenticacion = "google",
                Mensaje = "Identidad de Google verificada. Complete el código 2FA."
            }, null);
        }

        // Emitir JWT propio de Auth.Api (el ID token de Google nunca sustituye al JWT interno)
        var (jwt, expiresAt) = _jwtTokenService.GenerarTokenAcceso(user, roles, "google");
        return (StatusCodes.Status200OK, new AuthTokenResponse
        {
            Requiere2Fa = false,
            AccessToken = jwt,
            ExpiresAtUtc = expiresAt,
            UsuarioId = user.Id,
            Correo = user.Email ?? identidad.Email,
            NombreCompleto = user.NombreCompleto,
            Roles = roles,
            ProveedorAutenticacion = "google",
            Mensaje = "Inicio de sesión con Google validado en servidor y JWT propio emitido."
        }, null);
    }

    private IActionResult ResponderErrorGoogle(bool prefersJson, int statusCode, string mensaje)
    {
        if (prefersJson)
        {
            return StatusCode(statusCode, new { mensaje });
        }

        var frontendBase = (_configuration["Frontend:BaseUrl"] ?? "https://localhost:7001").TrimEnd('/');
        return Redirect($"{frontendBase}/index.html#google_error={Uri.EscapeDataString(mensaje)}");
    }

    private async Task<ApplicationUser?> ObtenerUsuarioActualAsync()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
            return null;

        var user = await _userManager.FindByIdAsync(userId);
        return user is not null && user.EstaActivo ? user : null;
    }

    private static string FormatearClaveManual(string unformattedKey)
    {
        var result = new StringBuilder();
        var currentPosition = 0;
        while (currentPosition + 4 < unformattedKey.Length)
        {
            result.Append(unformattedKey.AsSpan(currentPosition, 4)).Append(' ');
            currentPosition += 4;
        }
        if (currentPosition < unformattedKey.Length)
        {
            result.Append(unformattedKey.AsSpan(currentPosition));
        }
        return result.ToString().ToLowerInvariant();
    }
}
