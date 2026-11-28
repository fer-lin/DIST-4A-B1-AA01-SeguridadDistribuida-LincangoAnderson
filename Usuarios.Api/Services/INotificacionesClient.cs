using Usuarios.Api.DTOs;

namespace Usuarios.Api.Services;

public interface INotificacionesClient
{
    Task<bool> NotificarCambioPerfilAsync(NotificarCambioPerfilRequest request, CancellationToken cancellationToken = default);
}
