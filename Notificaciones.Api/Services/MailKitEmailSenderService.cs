using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Notificaciones.Api.Services;

/// <summary>
/// Envío real de correos electrónicos mediante SMTP utilizando MailKit.
/// No simula envíos ni registra credenciales, enlaces ni tokens en bitácoras.
/// </summary>
public class MailKitEmailSenderService : IEmailSenderService
{
    private readonly SmtpOptions _options;
    private readonly ILogger<MailKitEmailSenderService> _logger;

    public MailKitEmailSenderService(
        IOptions<SmtpOptions> options,
        ILogger<MailKitEmailSenderService> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task<(bool Exito, string? ErrorSanitizado)> EnviarCorreoHtmlAsync(
        string destinatario,
        string asunto,
        string cuerpoHtml,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.Host) ||
            string.IsNullOrWhiteSpace(_options.Username) ||
            string.IsNullOrWhiteSpace(_options.Password))
        {
            _logger.LogError("Configuración SMTP incompleta en User Secrets o variables de entorno.");
            return (false, "Configuración SMTP incompleta en el servidor de notificaciones.");
        }

        var fromEmail = string.IsNullOrWhiteSpace(_options.FromEmail)
            ? _options.Username
            : _options.FromEmail;

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_options.FromName, fromEmail));
        message.To.Add(MailboxAddress.Parse(destinatario));
        message.Subject = asunto;
        message.Body = new BodyBuilder
        {
            HtmlBody = cuerpoHtml
        }.ToMessageBody();

        using var client = new SmtpClient();
        client.Timeout = Math.Max(5, _options.TimeoutSeconds) * 1000;

        try
        {
            var socketOptions = _options.UseSsl
                ? SecureSocketOptions.SslOnConnect
                : (_options.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto);

            await client.ConnectAsync(_options.Host, _options.Port, socketOptions, cancellationToken);
            await client.AuthenticateAsync(_options.Username, _options.Password, cancellationToken);
            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);

            _logger.LogInformation("Correo enviado exitosamente al destinatario {Destinatario} con asunto '{Asunto}'.",
                destinatario, asunto);
            return (true, null);
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Tiempo de espera agotado al conectar o enviar correo SMTP para {Destinatario}.", destinatario);
            return (false, "Tiempo de espera agotado con el servidor SMTP.");
        }
        catch (Exception ex)
        {
            _logger.LogError("Fallo al enviar correo SMTP a {Destinatario}. Tipo de error: {ErrorType}.",
                destinatario, ex.GetType().Name);
            return (false, $"Error SMTP ({ex.GetType().Name}): no se pudo entregar el mensaje.");
        }
    }
}
