namespace Notificaciones.Api.Services;

public interface IEmailSenderService
{
    Task<(bool Exito, string? ErrorSanitizado)> EnviarCorreoHtmlAsync(
        string destinatario,
        string asunto,
        string cuerpoHtml,
        CancellationToken cancellationToken = default);
}
