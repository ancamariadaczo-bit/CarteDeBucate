using Microsoft.Extensions.Logging;

public sealed class InMemoryEmailSender : IEmailSender
{
    private readonly object _sync = new();
    private readonly List<EmailMessage> _sentMessages = [];
    private readonly ILogger<InMemoryEmailSender>? _logger;

    public InMemoryEmailSender()
    {
    }

    // Only for local development: the logged body holds account links and their tokens.
    public InMemoryEmailSender(ILogger<InMemoryEmailSender> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        _logger = logger;
    }

    public IReadOnlyList<EmailMessage> SentMessages
    {
        get
        {
            lock (_sync)
            {
                return _sentMessages.ToArray();
            }
        }
    }

    public Task SendAsync(
        EmailMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_sync)
        {
            _sentMessages.Add(message);
        }

        _logger?.LogInformation(
            "Development email to {Recipient}: {Subject}{NewLine}{Body}",
            message.Recipient,
            message.Subject,
            Environment.NewLine,
            message.PlainTextBody);

        return Task.CompletedTask;
    }
}
