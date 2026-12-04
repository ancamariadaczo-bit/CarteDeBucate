using Microsoft.Extensions.Logging;

public class InMemoryEmailSenderTests
{
    [Fact]
    public async Task SendAsync_WithLogger_ShouldKeepTheMessageAndLogItsLink()
    {
        RecordingLogger logger = new();
        InMemoryEmailSender sender = new(logger);
        EmailMessage message = CreateMessage();

        await sender.SendAsync(message);

        Assert.Same(message, Assert.Single(sender.SentMessages));
        (LogLevel level, string text) = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Information, level);
        Assert.Contains("anca@example.com", text);
        Assert.Contains("Reset your password", text);
        Assert.Contains("https://localhost:7080/Account/ResetPassword?token=abc", text);
        Assert.DoesNotContain("<a href", text);
    }

    [Fact]
    public async Task SendAsync_WithoutLogger_ShouldOnlyKeepTheMessage()
    {
        InMemoryEmailSender sender = new();
        EmailMessage message = CreateMessage();

        await sender.SendAsync(message);

        Assert.Same(message, Assert.Single(sender.SentMessages));
    }

    private static EmailMessage CreateMessage()
    {
        return new EmailMessage(
            "anca@example.com",
            "Reset your password",
            "<a href=\"https://localhost:7080/Account/ResetPassword?token=abc\">Reset</a>",
            "Reset your password:\nhttps://localhost:7080/Account/ResetPassword?token=abc",
            "password-reset-42");
    }

    private sealed class RecordingLogger : ILogger<InMemoryEmailSender>
    {
        public List<(LogLevel Level, string Text)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception)));
        }
    }
}
