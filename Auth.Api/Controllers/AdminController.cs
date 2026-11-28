using Auth.Api.Data;
using Auth.Api.DTOs;
using Auth.Api.Models;
using Auth.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Auth.Api.Controllers;

/// <summary>
/// Endpoints administrativos protegidos estrictamente para el rol Administrador.
/// </summary>
[ApiController]
[Route("api/admin")]
[Authorize(Roles = AdminSeeder.RolAdministrador)]
public class AdminController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IUsuariosApiClient _usuariosApiClient;

    public AdminController(
        UserManager<ApplicationUser> userManager,
        IUsuariosApiClient usuariosApiClient)
    {
        _userManager = userManager;
        _usuariosApiClient = usuariosApiClient;
    }

    [HttpGet("usuarios")]
    public async Task<ActionResult<IEnumerable<AdminUsuarioDto>>> ListarUsuarios(CancellationToken cancellationToken)
    {
        var usuarios = await _userManager.Users
            .OrderByDescending(u => u.FechaCreacionUtc)
            .ToListAsync(cancellationToken);

        var resultado = new List<AdminUsuarioDto>(usuarios.Count);
        foreach (var u in usuarios)
        {
            var roles = await _userManager.GetRolesAsync(u);
            resultado.Add(new AdminUsuarioDto
            {
                UsuarioId = u.Id,
                Correo = u.Email ?? string.Empty,
                NombreCompleto = u.NombreCompleto,
                Roles = roles,
                EstaActivo = u.EstaActivo,
                GoogleVinculado = !string.IsNullOrWhiteSpace(u.GoogleSubject),
                TwoFactorEnabled = u.TwoFactorEnabled,
                LockoutEnd = u.LockoutEnd,
                FechaCreacionUtc = u.FechaCreacionUtc
            });
        }

        return Ok(resultado);
    }

    /// <summary>
    /// Asigna o cambia el rol de un usuario entre Cliente y Administrador,
    /// protegiendo siempre al último administrador activo del sistema.
    /// </summary>
    [HttpPut("usuarios/{usuarioId}/rol")]
    public async Task<IActionResult> CambiarRol(string usuarioId, [FromBody] CambiarRolRequest request)
    {
        var nuevoRol = request.NuevoRol.Trim();
        if (nuevoRol is not (AdminSeeder.RolCliente or AdminSeeder.RolAdministrador))
        {
            return BadRequest(new { mensaje = "Rol inválido. Los roles permitidos son 'Cliente' o 'Administrador'." });
        }

        var user = await _userManager.FindByIdAsync(usuarioId);
        if (user is null)
        {
            return NotFound(new { mensaje = "Usuario no encontrado." });
        }

        var rolesActuales = await _userManager.GetRolesAsync(user);
        var esAdminActual = rolesActuales.Contains(AdminSeeder.RolAdministrador);

        if (esAdminActual && nuevoRol != AdminSeeder.RolAdministrador && user.EstaActivo)
        {
            var adminsActivos = await ContarAdministradoresActivosAsync();
            if (adminsActivos <= 1)
            {
                return Conflict(new
                {
                    mensaje = "Operación bloqueada: no se puede quitar el rol al último Administrador activo del sistema."
                });
            }
        }

        if (rolesActuales.Count > 0)
        {
            await _userManager.RemoveFromRolesAsync(user, rolesActuales);
        }

        await _userManager.AddToRoleAsync(user, nuevoRol);
        user.FechaActualizacionUtc = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);

        return Ok(new
        {
            mensaje = $"Rol del usuario actualizado a '{nuevoRol}'.",
            usuarioId = user.Id,
            nuevoRol
        });
    }

    /// <summary>
    /// Habilita o deshabilita una cuenta protegiendo al último administrador activo.
    /// </summary>
    [HttpPut("usuarios/{usuarioId}/estado")]
    public async Task<IActionResult> CambiarEstado(string usuarioId, [FromBody] CambiarEstadoRequest request)
    {
        var user = await _userManager.FindByIdAsync(usuarioId);
        if (user is null)
        {
            return NotFound(new { mensaje = "Usuario no encontrado." });
        }

        if (!request.EstaActivo && user.EstaActivo && await _userManager.IsInRoleAsync(user, AdminSeeder.RolAdministrador))
        {
            var adminsActivos = await ContarAdministradoresActivosAsync();
            if (adminsActivos <= 1)
            {
                return Conflict(new
                {
                    mensaje = "Operación bloqueada: no se puede deshabilitar al último Administrador activo del sistema."
                });
            }
        }

        user.EstaActivo = request.EstaActivo;
        user.FechaActualizacionUtc = DateTime.UtcNow;
        await _userManager.UpdateAsync(user);

        return Ok(new
        {
            mensaje = request.EstaActivo ? "Cuenta habilitada correctamente." : "Cuenta deshabilitada correctamente.",
            usuarioId = user.Id,
            estaActivo = user.EstaActivo
        });
    }

    /// <summary>
    /// Permite sincronizar el perfil en UsuariosDB para cuentas sembradas inicialmente (como el Administrador semilla).
    /// </summary>
    [HttpPost("usuarios/{usuarioId}/sincronizar-perfil")]
    public async Task<IActionResult> SincronizarPerfil(string usuarioId, CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByIdAsync(usuarioId);
        if (user is null)
        {
            return NotFound(new { mensaje = "Usuario no encontrado." });
        }

        var result = await _usuariosApiClient.CrearPerfilAsync(
            new CrearPerfilInternoDto
            {
                UsuarioId = user.Id,
                NombreCompleto = user.NombreCompleto,
                Correo = user.Email ?? string.Empty
            },
            null,
            cancellationToken);

        if (!result.Exito)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                mensaje = result.Detalle ?? "No se pudo sincronizar el perfil en Usuarios.Api."
            });
        }

        return Ok(new { mensaje = "Perfil sincronizado en Usuarios.Api." });
    }

    private async Task<int> ContarAdministradoresActivosAsync()
    {
        var admins = await _userManager.GetUsersInRoleAsync(AdminSeeder.RolAdministrador);
        return admins.Count(a => a.EstaActivo);
    }
}
