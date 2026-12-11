using System.Net;
using System.Text;

namespace Pontua.Tests.Support;

/// <summary><see cref="HttpMessageHandler"/> falso: grava as requisições (com o corpo lido) e responde em fila ou por regra.</summary>
internal sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> _responses = new();

    public List<CapturedRequest> Requests { get; } = new();

    public Func<HttpRequestMessage, HttpResponseMessage>? Default { get; set; }

    public FakeHttpHandler Respond(HttpStatusCode status, string json = "{}")
    {
        _responses.Enqueue(_ => Json(status, json));
        return this;
    }

    public FakeHttpHandler RespondBytes(HttpStatusCode status, byte[] content, string contentType)
    {
        _responses.Enqueue(_ =>
        {
            var body = new ByteArrayContent(content);
            body.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
            return new HttpResponseMessage(status) { Content = body };
        });
        return this;
    }

    public FakeHttpHandler Throw(Exception exception)
    {
        _responses.Enqueue(_ => throw exception);
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new CapturedRequest(request.Method, request.RequestUri!, request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value)), body));
        if (_responses.Count > 0)
            return _responses.Dequeue()(request);
        return Default?.Invoke(request) ?? Json(HttpStatusCode.OK, "{}");
    }

    public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

internal sealed record CapturedRequest(HttpMethod Method, Uri Uri, Dictionary<string, string> Headers, string? Body);
