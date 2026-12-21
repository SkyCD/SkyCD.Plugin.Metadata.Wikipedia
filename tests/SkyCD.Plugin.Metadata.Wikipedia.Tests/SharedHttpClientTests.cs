using SkyCD.Plugin.Metadata.Wikipedia.Exceptions;
using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using SkyCD.Plugin.Runtime.Factories;
using SkyCD.SDK.Scanning.Metadata.Gathering;
using SkyCD.SDK.Networking;
using SkyCD.TestSupport;
using Xunit;

namespace SkyCD.Plugin.Metadata.Wikipedia.Tests;

public sealed class SharedHttpClientTests
{
    private static readonly Version HostVersion = new(3, 7, 42);

    [Fact]
    public async Task MetadataLookupsUseSharedTransport()
    {
        const string title = "Example";
        using var handler = new StubHandler
        {
            ResponseBody = """{"title":"Example","extract":"A synopsis."}"""
        };
        using var client = new HttpClient(handler);
        var network = new TestNetworkAvailability(false);
        var http = new SharedHttpClient(client, TimeProvider.System, HostVersion, network);
        var plugin = new WikipediaMetadataPlugin(http, new RecordingTranslationService());
        var request = new MetadataGatheringInput { Path = "https://en.wikipedia.org/wiki/Example" };
        using var cancellation = new CancellationTokenSource();

        var pending = plugin.GatherAsync(request, OnlineMetadataTestRequest.VideoProperties(), cancellation.Token);
        Assert.False(pending.IsCompleted);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(0, handler.RequestCount);

        network.SetOnline(true);
        var properties = OnlineMetadataTestRequest.VideoProperties();
        var success = await plugin.GatherAsync(request, properties, CancellationToken.None);
        Assert.False(success.Skipped);
        Assert.Equal(title, properties["Title"]);
        Assert.Equal($"SkyCD/{HostVersion} (+https://github.com/SkyCD/SkyCD)", handler.UserAgent);

        handler.StatusCode = HttpStatusCode.ServiceUnavailable;
        var failure = await Assert.ThrowsAsync<LookupRequestFailedException>(() =>
            plugin.GatherAsync(request, OnlineMetadataTestRequest.VideoProperties(), CancellationToken.None));
        Assert.Contains("HttpRequestException", failure.Message);
        Assert.Contains("503", failure.Message);
        var httpError = Assert.IsType<HttpRequestException>(failure.InnerException);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, httpError.StatusCode);
        Assert.NotNull(failure.SourceUrl);
        Assert.Equal(2, handler.RequestCount);
    }

    private sealed class TestNetworkAvailability(bool isOnline = true) : INetworkAvailability
    {
        public bool IsOnline { get; private set; } = isOnline;
        public event EventHandler? ChangedState;

        public void SetOnline(bool available)
        {
            IsOnline = available;
            ChangedState?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        public int RequestCount { get; private set; }
        public string UserAgent { get; private set; } = "";
        public HttpMethod? Method { get; private set; }
        public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.OK;
        public string ResponseBody { get; init; } = "{}";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestCount++;
            UserAgent = request.Headers.UserAgent.ToString();
            Method = request.Method;
            var content = request.Content is { } body
                ? new ByteArrayContent(await body.ReadAsByteArrayAsync(cancellationToken))
                : new StringContent(ResponseBody);
            return new HttpResponseMessage(StatusCode) { Content = content };
        }
    }
}
