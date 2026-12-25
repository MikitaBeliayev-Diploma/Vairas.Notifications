namespace Vairas.Notifications.Tests.Infrastructure;

/// <summary>
/// Mocks of the outgoing HTTP transport for unit tests of one client: the test itself decides what the other side
/// answers to each request.
/// </summary>
public static class DependencyTransport
{
    /// <summary>A transport that answers every request with what <paramref name="respond"/> returns.</summary>
    public static HttpMessageHandler Answering(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        return AnsweringAsync(request => Task.FromResult(respond(request)));
    }

    /// <summary>The same for an answer that has to read the request first.</summary>
    public static HttpMessageHandler AnsweringAsync(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond)
    {
        var transport = new Mock<HttpMessageHandler>();
        transport
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            )
            .Returns<HttpRequestMessage, CancellationToken>((request, _) => respond(request));
        return transport.Object;
    }

    /// <summary>A client factory that gives the same client for every name.</summary>
    public static IHttpClientFactory FactoryOf(HttpClient client)
    {
        var clients = new Mock<IHttpClientFactory>();
        clients.Setup(x => x.CreateClient(It.IsAny<string>())).Returns(client);
        return clients.Object;
    }

    /// <summary>A provider of the token of this service that always gives the same token.</summary>
    public static IWorkloadTokenProvider TokensOf(string token)
    {
        var tokens = new Mock<IWorkloadTokenProvider>();
        tokens.Setup(x => x.GetAsync(It.IsAny<CancellationToken>())).ReturnsAsync(token);
        return tokens.Object;
    }

    public static HttpResponseMessage Json(object body, HttpStatusCode status = HttpStatusCode.OK)
    {
        return new(status) { Content = JsonContent.Create(body) };
    }
}
