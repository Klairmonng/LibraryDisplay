using System.Net;
using System.Text;
using LibraryDisplay.Core.Metadata;

namespace LibraryDisplay.Core.Tests.Metadata;

/// <summary>Serves canned responses by URL substring and records requests.</summary>
internal sealed class FakeHandler : HttpMessageHandler
{
    private readonly List<(string UrlPart, Func<HttpResponseMessage> Respond)> _routes = [];

    public List<Uri> Requests { get; } = [];

    public FakeHandler Route(string urlPart, HttpStatusCode status, string body = "{}")
    {
        _routes.Add((urlPart, () => new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") }));
        return this;
    }

    public FakeHandler RouteFixture(string urlPart, string fixture) => Route(urlPart, HttpStatusCode.OK, Fixtures.Read(fixture));

    public FakeHandler Route(string urlPart, Func<HttpResponseMessage> respond)
    {
        _routes.Add((urlPart, respond));
        return this;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request.RequestUri!);
        var url = request.RequestUri!.AbsoluteUri;
        foreach (var (part, respond) in _routes)
        {
            if (url.Contains(part, StringComparison.Ordinal))
            {
                return Task.FromResult(respond());
            }
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("not found") });
    }
}

internal static class Fixtures
{
    public static string Read(string relativePath) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", relativePath));

    public static byte[] ReadBytes(string relativePath) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", relativePath));

    public static ProviderHttp Http(FakeHandler handler) =>
        new(ProviderHttp.CreateDefaultClient(handler), new RateGate(TimeSpan.Zero));
}
