using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Text;
using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace BrainTrain.Api.Services;

/// <summary>Correo de texto plano (sin HTML: nada que inyectar).</summary>
public sealed record EmailMessage(string To, string Subject, string Body);

/// <summary>Envío de correos de la cuenta. Sin configuración, la función queda desactivada.</summary>
public interface IEmailSender
{
    bool IsConfigured { get; }
    Task SendAsync(EmailMessage message, CancellationToken ct);
}

/// <summary>SMTP con System.Net.Mail (Email:Smtp:Host/Port/User/Password/From/UseSsl).</summary>
public sealed class SmtpEmailSender(IOptions<EmailOptions> options) : IEmailSender
{
    private readonly SmtpOptions _smtp = options.Value.Smtp;

    public bool IsConfigured => _smtp.IsConfigured;

    public async Task SendAsync(EmailMessage message, CancellationToken ct)
    {
        if (!IsConfigured)
            throw new InvalidOperationException("SMTP no configurado (Email__Smtp__Host / Email__Smtp__From).");

        using var mail = new MailMessage
        {
            From = new MailAddress(_smtp.From),
            Subject = message.Subject,
            SubjectEncoding = Encoding.UTF8,
            Body = message.Body,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = false
        };
        mail.To.Add(new MailAddress(message.To));

        // SmtpClient no es seguro entre hilos: uno por envío (el volumen es bajo).
        using var client = new SmtpClient(_smtp.Host, _smtp.Port)
        {
            EnableSsl = _smtp.UseSsl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = 30_000
        };
        if (!string.IsNullOrEmpty(_smtp.User))
            client.Credentials = new NetworkCredential(_smtp.User, _smtp.Password);
        await client.SendMailAsync(mail, ct);
    }
}

/// <summary>
/// Cola en memoria de correos por enviar. Las peticiones solo encolan y responden enseguida:
/// así el tiempo de respuesta no delata si el correo existe (forgot-password siempre responde
/// 202) y un SMTP lento o caído no bloquea la API.
/// </summary>
public sealed class EmailQueue
{
    private readonly Channel<EmailMessage> _channel = Channel.CreateBounded<EmailMessage>(
        new BoundedChannelOptions(1000) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });

    /// <summary>false si la cola está llena (el correo no se envía).</summary>
    public bool TryEnqueue(EmailMessage message) => _channel.Writer.TryWrite(message);

    public IAsyncEnumerable<EmailMessage> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}

/// <summary>Envía en segundo plano lo encolado; un fallo se registra y no detiene la cola.</summary>
public sealed class EmailDispatcher(EmailQueue queue, IEmailSender sender, ILogger<EmailDispatcher> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await sender.SendAsync(message, stoppingToken);
            }
            catch (Exception e) when (e is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                // Sin la dirección en el log: es un dato personal.
                logger.LogError(e, "No se pudo enviar el correo «{Subject}»", message.Subject);
            }
        }
    }
}

/// <summary>Textos de los correos de la cuenta en español, inglés y portugués.</summary>
public static class AccountEmails
{
    public static EmailMessage PasswordReset(string to, string displayName, string code, string language, int minutes)
    {
        var m = minutes.ToString(CultureInfo.InvariantCulture);
        return language switch
        {
            "en" => new EmailMessage(to, "Your BrainTrain password reset code",
                $"Hi {displayName},\n\nYour code to reset your BrainTrain password is:\n\n    {code}\n\n" +
                $"It expires in {m} minutes. Enter it in the app together with your new password.\n\n" +
                "If you didn't ask for it, just ignore this email: your password stays the same.\n"),
            "pt" => new EmailMessage(to, "Seu código para recuperar a senha do BrainTrain",
                $"Olá, {displayName}:\n\nSeu código para redefinir a senha do BrainTrain é:\n\n    {code}\n\n" +
                $"Ele vence em {m} minutos. Digite-o no app junto com a sua nova senha.\n\n" +
                "Se você não pediu, ignore este e-mail: sua senha continua a mesma.\n"),
            _ => new EmailMessage(to, "Tu código para recuperar la contraseña de BrainTrain",
                $"Hola, {displayName}:\n\nTu código para restablecer la contraseña de BrainTrain es:\n\n    {code}\n\n" +
                $"Vence en {m} minutos. Escríbelo en la app junto con tu nueva contraseña.\n\n" +
                "Si no lo pediste tú, ignora este correo: tu contraseña sigue igual.\n")
        };
    }
}
