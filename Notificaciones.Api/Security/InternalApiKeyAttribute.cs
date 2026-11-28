using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Notificaciones.Api.Security;

/// <summary>
/// Protege los endpoints internos de envío de correos exigiendo la credencial de servicio
/// compartida en la cabecera X-Internal-Api-Key mediante comparación en tiempo constante.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class InternalApiKeyAttribute : Attribute, IAsyncActionFilter
{
    public const string HeaderName = "X-Internal-Api-Key";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var configuration = context.HttpContext.RequestServices.GetRequiredService<IConfiguration>();
        var configuredKey = configuration["InternalServices:ApiKey"];

        if (string.IsNullOrWhiteSpace(configuredKey))
        {
            context.Result = new ObjectResult(new
            {
                mensaje = "La credencial interna de servicio no está configurada en el servidor."
            })
            {
                StatusCode = StatusCodes.Status500InternalServerError
            };
            return;
        }

        if (!context.HttpContext.Request.Headers.TryGetValue(HeaderName, out var providedValues))
        {
            context.Result = new UnauthorizedObjectResult(new
            {
                mensaje = "Acceso denegado: este endpoint es de uso interno exclusivo entre microservicios autorizados."
            });
            return;
        }

        var providedKey = providedValues.ToString();
        var expectedBytes = Encoding.UTF8.GetBytes(configuredKey);
        var providedBytes = Encoding.UTF8.GetBytes(providedKey);

        if (expectedBytes.Length != providedBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes))
        {
            context.Result = new UnauthorizedObjectResult(new
            {
                mensaje = "Acceso denegado: credencial interna de servicio inválida."
            });
            return;
        }

        await next();
    }
}
