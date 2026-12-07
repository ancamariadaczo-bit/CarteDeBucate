using Amazon.Runtime;
using Microsoft.AspNetCore.WebUtilities;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

public sealed class FakeS3Handler : HttpMessageHandler
{
    private record PendingWrite(string Key, string Body, string? IfMatch, string? IfNoneMatch);

    private PendingWrite? _delayedCommit;

    public Dictionary<string, (string Body, string ETag)> Objects { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Pages { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, (HttpStatusCode Status, string ErrorCode)> Errors { get; } = new(StringComparer.Ordinal);
    public List<string> RequestedContinuations { get; } = [];
    public CommitFailure CommitFault { get; set; }
    public (HttpStatusCode Status, string ErrorCode)? PutError { get; set; }

    public enum CommitFailure
    {
        None,
        LoseResponse,
        DelayWrite
    }

    public HttpClientFactory CreateClientFactory() => new FakeS3HttpClientFactory(this);

    public void Store(string key, string body)
    {
        // S3 uses the MD5 digest as the ETag for a single-part SSE-S3 object.
        string digest = Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(body)));
        Objects[key] = (body, $"\"{digest}\"");
    }

    public HttpStatusCode ApplyDelayedCommit() => Apply(Assert.IsType<PendingWrite>(_delayedCommit));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Uri uri = Assert.IsType<Uri>(request.RequestUri, exactMatch: false);
        string key = uri.AbsolutePath.TrimStart('/');
        if (request.Method == HttpMethod.Get)
        {
            if (uri.Query.Contains("list-type=2", StringComparison.Ordinal))
            {
                var query = QueryHelpers.ParseQuery(uri.Query);
                Assert.Equal("v1/accounts/", query["prefix"].ToString());
                string continuation = query.GetValueOrDefault("continuation-token").ToString();
                RequestedContinuations.Add(continuation);
                return Response(HttpStatusCode.OK, Pages[continuation]);
            }

            if (Errors.TryGetValue(key, out var error))
            {
                return Error(error.Status, error.ErrorCode);
            }

            return Objects.TryGetValue(key, out var stored)
                ? Response(HttpStatusCode.OK, stored.Body, stored.ETag)
                : Error(HttpStatusCode.NotFound, "NoSuchKey");
        }

        Assert.Equal(HttpMethod.Put, request.Method);
        if (PutError is { } putError)
        {
            return Error(putError.Status, putError.ErrorCode);
        }

        string body = await request.Content!.ReadAsStringAsync(cancellationToken);
        var write = new PendingWrite(key, body, Header(request, "If-Match"), Header(request, "If-None-Match"));
        using JsonDocument document = JsonDocument.Parse(body);
        if (document.RootElement.GetProperty("state").GetString() == "Committed")
        {
            switch (CommitFault)
            {
                case CommitFailure.LoseResponse:
                    Assert.Equal(HttpStatusCode.OK, Apply(write));
                    throw new TaskCanceledException("Simulated response timeout after S3 committed the write.");
                case CommitFailure.DelayWrite:
                    _delayedCommit = write;
                    throw new TaskCanceledException("Simulated response timeout before S3 evaluated the write.");
            }
        }

        return Apply(write) == HttpStatusCode.OK
            ? Response(HttpStatusCode.OK, "", Objects[key].ETag)
            : Error(HttpStatusCode.PreconditionFailed, "PreconditionFailed");
    }

    private HttpStatusCode Apply(PendingWrite write)
    {
        if (Objects.TryGetValue(write.Key, out var current)
            ? write.IfMatch != current.ETag || write.IfNoneMatch is not null
            : write.IfNoneMatch != "*" || write.IfMatch is not null)
        {
            return HttpStatusCode.PreconditionFailed;
        }

        Store(write.Key, write.Body);
        return HttpStatusCode.OK;
    }

    private static string? Header(HttpRequestMessage request, string header) =>
        request.Headers.TryGetValues(header, out IEnumerable<string>? values) ? Assert.Single(values) : null;

    private static HttpResponseMessage Error(HttpStatusCode status, string code) =>
        new(status) { Content = new StringContent($"<Error><Code>{code}</Code><Message>{code}</Message></Error>", Encoding.UTF8, "application/xml") };

    private static HttpResponseMessage Response(HttpStatusCode status, string body, string? etag = null)
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8) };
        if (etag is not null)
        {
            response.Headers.ETag = System.Net.Http.Headers.EntityTagHeaderValue.Parse(etag);
        }

        return response;
    }

    private sealed class FakeS3HttpClientFactory(FakeS3Handler handler) : HttpClientFactory
    {
        public override HttpClient CreateHttpClient(IClientConfig clientConfig) => new(handler, disposeHandler: false);
    }
}
