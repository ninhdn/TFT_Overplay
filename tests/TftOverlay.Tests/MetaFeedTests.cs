using System.Net;
using System.Text.Json;
using TftOverlay.Core.Models;
using TftOverlay.Core.Services;
using TftOverlay.Core.Storage;

namespace TftOverlay.Tests;

public sealed class MetaFeedTests
{
    private sealed class StubFeedHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _fn;
        public Uri? LastUri { get; private set; }

        public StubFeedHandler(Func<HttpRequestMessage, HttpResponseMessage> fn) => _fn = fn;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastUri = request.RequestUri;
            return Task.FromResult(_fn(request));
        }
    }

    [Fact]
    public void BuildCacheBustedUrl_AppendsQueryProperly()
    {
        Assert.Equal("https://example.com/meta.json?t=123", MetaFeedService.BuildCacheBustedUrl("https://example.com/meta.json", 123));
        Assert.Equal("https://example.com/meta.json?v=1&t=123", MetaFeedService.BuildCacheBustedUrl("https://example.com/meta.json?v=1", 123));
    }

    [Fact]
    public async Task FetchAsync_ParsesValidMetaSnapshot_WithCacheBuster()
    {
        var payload = new MetaSnapshot
        {
            SetNumber = 19,
            PatchVersion = "16.23.1",
            Region = "VN2+KR",
            SampleMatchCount = 90,
            Source = "Riot API (VN2+KR)",
            Comps = [new MetaComp { Id = "c1", Name = "Rock Vayne", Tier = "S", AvgPlacement = 3.2 }]
        };

        var handler = new StubFeedHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload, JsonFileStore.DefaultOptions))
        });

        using var http = new HttpClient(handler);
        var feed = new MetaFeedService(http);

        var snap = await feed.FetchAsync("https://raw.githubusercontent.com/ninhdn/TFT_Overplay/main/data/meta-latest.json");

        Assert.Equal(19, snap.SetNumber);
        Assert.Single(snap.Comps);
        Assert.Contains("?t=", handler.LastUri!.Query);
    }

    [Theory]
    [InlineData("ftp://invalid-scheme/meta.json")]
    [InlineData("not-a-url")]
    public async Task FetchAsync_RejectsInvalidUrls(string badUrl)
    {
        using var http = new HttpClient(new StubFeedHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));
        var feed = new MetaFeedService(http);

        await Assert.ThrowsAsync<InvalidOperationException>(() => feed.FetchAsync(badUrl));
    }

    [Fact]
    public async Task FetchAsync_ThrowsCleanErrorOn404OrEmptyComps()
    {
        using var http404 = new HttpClient(new StubFeedHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
        var feed404 = new MetaFeedService(http404);
        var ex1 = await Assert.ThrowsAsync<InvalidOperationException>(() => feed404.FetchAsync("https://example.com/meta.json"));
        Assert.Contains("404", ex1.Message);

        var emptyPayload = new MetaSnapshot { SetNumber = 19, Comps = [] };
        using var httpEmpty = new HttpClient(new StubFeedHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(JsonSerializer.Serialize(emptyPayload, JsonFileStore.DefaultOptions))
        }));
        var feedEmpty = new MetaFeedService(httpEmpty);
        await Assert.ThrowsAsync<InvalidOperationException>(() => feedEmpty.FetchAsync("https://example.com/meta.json"));
    }

    [Fact]
    public void AppPaths_AutoUpgradesStaleConfiguredSetToLatestCachedSet()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"tft-setupgrade-test-{Guid.NewGuid():N}");
        try
        {
            var paths = new AppPaths(tempDir);
            paths.EnsureDirectories();
            File.WriteAllText(paths.GetStaticCatalogPath(18), "{}");
            File.WriteAllText(paths.GetStaticCatalogPath(19), "{}");

            var latest = paths.DetectLatestCachedSet();
            Assert.Equal(19, latest);
            Assert.Equal(19, AppPaths.ResolveTargetSetNumber(18, latest));
            Assert.Equal(19, AppPaths.ResolveTargetSetNumber(0, latest));
            Assert.Equal(19, AppPaths.ResolveTargetSetNumber(19, 18));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }
}
