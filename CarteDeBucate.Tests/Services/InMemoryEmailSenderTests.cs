public class InMemoryEmailSenderTests
{
    [Fact]
    public async Task SendAsync_ShouldKeepMessagesInSendingOrder()
    {
        InMemoryEmailSender sender = new InMemoryEmailSender();
        EmailMessage first = CreateMessage("first@example.com");
        EmailMessage second = CreateMessage("second@example.com");

        await sender.SendAsync(first);
        await sender.SendAsync(second);

        Assert.Equal([first, second], sender.SentMessages);
    }

    [Fact]
    public async Task SentMessages_ShouldBeASnapshotThatLaterSendsDoNotChange()
    {
        InMemoryEmailSender sender = new InMemoryEmailSender();
        await sender.SendAsync(CreateMessage("first@example.com"));

        IReadOnlyList<EmailMessage> snapshot = sender.SentMessages;
        await sender.SendAsync(CreateMessage("second@example.com"));

        Assert.Single(snapshot);
        Assert.Equal(2, sender.SentMessages.Count);
    }

    [Fact]
    public async Task SendAsync_WithNullMessage_ShouldThrow()
    {
        InMemoryEmailSender sender = new InMemoryEmailSender();

        await Assert.ThrowsAsync<ArgumentNullException>(() => sender.SendAsync(null!));
    }

    [Fact]
    public async Task SendAsync_WhenCancelled_ShouldThrowAndNotRecordTheMessage()
    {
        InMemoryEmailSender sender = new InMemoryEmailSender();
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => sender.SendAsync(CreateMessage("first@example.com"), cancellation.Token));

        Assert.Empty(sender.SentMessages);
    }

    private static EmailMessage CreateMessage(string recipient)
    {
        return new EmailMessage(
            recipient,
            "Subject",
            "<p>HTML body</p>",
            "Plain-text body",
            $"test/{recipient}");
    }
}
