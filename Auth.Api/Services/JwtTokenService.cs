using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Auth.Api.Models;
using Microsoft.IdentityModel.Tokens;

namespace Auth.Api.Services;

public interface IJwtTokenService
{
    (string Token, DateTime ExpiresAtUtc) GenerarTokenAcceso(ApplicationUser user, IList<string> roles, string proveedor);
    string GenerarTokenTemporal2Fa(ApplicationUser user, string proveedor);
    (bool Valido, string? UsuarioId, string? Proveedor) ValidarTokenTemporal2Fa(string token);
}

public class JwtTokenService : IJwtTokenService
{
    private const string TwoFactorAudience = "Auth.Api.2FA.Challenge";
    private readonly IConfiguration _configuration;

    public JwtTokenService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public (string Token, DateTime ExpiresAtUtc) GenerarTokenAcceso(
        ApplicationUser user,
        IList<string> roles,
        string proveedor)
    {
        var secret = _configuration["Jwt:SecretKey"]
            ?? throw new InvalidOperationException("Jwt:SecretKey no está configurado.");
        var issuer = _configuration["Jwt:Issuer"] ?? "Auth.Api";
        var audience = _configuration["Jwt:Audience"] ?? "SistemaComercial.Apis";
        var expirationMinutes = _configuration.GetValue<int?>("Jwt:ExpirationMinutes") ?? 60;

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(ClaimTypes.NameIdentifier, user.Id),
            new(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
            new(ClaimTypes.Email, user.Email ?? string.Empty),
            new(ClaimTypes.Name, user.NombreCompleto),
            new("auth_provider", proveedor),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        foreach (var role in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expiresAtUtc = DateTime.UtcNow.AddMinutes(expirationMinutes);

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expiresAtUtc,
            signingCredentials: credentials);

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAtUtc);
    }

    /// <summary>
    /// Emite un token temporal (5 minutos) con audiencia restringida exclusivamente al paso de verificación 2FA.
    /// Este token es rechazado por Usuarios.Api y por cualquier ruta protegida estándar.
    /// </summary>
    public string GenerarTokenTemporal2Fa(ApplicationUser user, string proveedor)
    {
        var secret = _configuration["Jwt:SecretKey"]
            ?? throw new InvalidOperationException("Jwt:SecretKey no está configurado.");
        var issuer = _configuration["Jwt:Issuer"] ?? "Auth.Api";

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new("purpose", "2fa_pending"),
            new("auth_provider", proveedor),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: TwoFactorAudience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: DateTime.UtcNow.AddMinutes(5),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public (bool Valido, string? UsuarioId, string? Proveedor) ValidarTokenTemporal2Fa(string token)
    {
        var secret = _configuration["Jwt:SecretKey"];
        if (string.IsNullOrWhiteSpace(secret))
            return (false, null, null);

        var issuer = _configuration["Jwt:Issuer"] ?? "Auth.Api";
        var handler = new JwtSecurityTokenHandler();

        try
        {
            var principal = handler.ValidateToken(token, new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
                ValidateIssuer = true,
                ValidIssuer = issuer,
                ValidateAudience = true,
                ValidAudience = TwoFactorAudience,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero
            }, out _);

            var purpose = principal.FindFirstValue("purpose");
            var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? principal.FindFirstValue(JwtRegisteredClaimNames.Sub);
            var provider = principal.FindFirstValue("auth_provider") ?? "local";

            if (purpose != "2fa_pending" || string.IsNullOrWhiteSpace(userId))
                return (false, null, null);

            return (true, userId, provider);
        }
        catch
        {
            return (false, null, null);
        }
    }
}
