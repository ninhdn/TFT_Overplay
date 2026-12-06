using System.Net;
using System.Net.Http.Headers;
using TftOverlay.Core.Services;

namespace TftOverlay.Tests;

public sealed class RiotApiClientTests
{
    private sealed class StubHttpHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, int, HttpResponseMessage> _responder;
        public int CallCount { get; private set; }

        public StubHttpHandler(Func<HttpRequestMessage, int, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(_responder(request, CallCount));
        }
    }

    [Theory]
    [InlineData("VN2", "vn2.api.riotgames.com", "sea.api.riotgames.com")]
    [InlineData("SG2", "sg2.api.riotgames.com", "sea.api.riotgames.com")]
    [InlineData("TW2", "tw2.api.riotgames.com", "sea.api.riotgames.com")]
    [InlineData("KR", "kr.api.riotgames.com", "asia.api.riotgames.com")]
    [InlineData("JP1", "jp1.api.riotgames.com", "asia.api.riotgames.com")]
    [InlineData("NA1", "na1.api.riotgames.com", "americas.api.riotgames.com")]
    [InlineData("EUW1", "euw1.api.riotgames.com", "europe.api.riotgames.com")]
    public void RegionRouting_MapsCorrectPlatformAndRegionalHosts(string region, string expectedPlatform, string expectedRegional)
    {
        Assert.Equal(expectedPlatform, RiotApiClient.GetPlatformHost(region));
        Assert.Equal(expectedRegional, RiotApiClient.GetRegionalRoutingHost(region));
    }

    [Fact]
    public async Task MissingApiKey_ThrowsMissingApiKey()
    {
        using var http = new HttpClient(new StubHttpHandler((_, _) => new HttpResponseMessage(HttpStatusCode.OK)));
        var client = new RiotApiClient(http, new RiotRateLimiter());

        var ex = await Assert.ThrowsAsync<RiotApiException>(() => client.ValidateKeyAsync("VN2", "   "));
        Assert.Equal(RiotApiErrorKind.MissingApiKey, ex.Kind);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task UnauthorizedOrForbidden_ThrowsInvalidOrExpiredApiKey(HttpStatusCode status)
    {
        using var http = new HttpClient(new StubHttpHandler((_, _) => new HttpResponseMessage(status)));
        var client = new RiotApiClient(http, new RiotRateLimiter());

        var ex = await Assert.ThrowsAsync<RiotApiException>(() => client.ValidateKeyAsync("VN2", "TEST-DUMMY-KEY"));
        Assert.Equal(RiotApiErrorKind.InvalidOrExpiredApiKey, ex.Kind);
    }

    [Fact]
    public async Task RateLimited429_RetriesAndSucceeds()
    {
        var handler = new StubHttpHandler((_, attempt) =>
        {
            if (attempt == 1)
            {
                var r429 = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                r429.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMilliseconds(10));
                return r429;
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"tier":"CHALLENGER","queue":"RANKED_TFT","entries":[]}""")
            };
        });

        using var http = new HttpClient(handler);
        var clock = DateTimeOffset.UtcNow;
        var limiter = new RiotRateLimiter(
            utcNow: () => clock,
            delayAsync: (d, _) => { clock += d; return Task.CompletedTask; });
        var client = new RiotApiClient(http, limiter);

        var league = await client.GetChallengerLeagueAsync("VN2", "TEST-DUMMY-KEY");

        Assert.Equal(2, handler.CallCount);
        Assert.Equal("CHALLENGER", league.Tier);
    }

    [Fact]
    public async Task RateLimited429_ExhaustsRetriesAndThrowsRateLimited()
    {
        var handler = new StubHttpHandler((_, _) =>
        {
            var r429 = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            r429.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMilliseconds(5));
            return r429;
        });

        using var http = new HttpClient(handler);
        var clock = DateTimeOffset.UtcNow;
        var limiter = new RiotRateLimiter(
            utcNow: () => clock,
            delayAsync: (d, _) => { clock += d; return Task.CompletedTask; });
        var client = new RiotApiClient(http, limiter);

        var ex = await Assert.ThrowsAsync<RiotApiException>(() => client.GetChallengerLeagueAsync("KR", "TEST-DUMMY-KEY"));
        Assert.Equal(3, handler.CallCount);
        Assert.Equal(RiotApiErrorKind.RateLimited, ex.Kind);
    }

    [Fact]
    public async Task NotFound404_ThrowsNotFoundImmediatelyWithoutRetry()
    {
        var handler = new StubHttpHandler((_, _) => new HttpResponseMessage(HttpStatusCode.NotFound));
        using var http = new HttpClient(handler);
        var client = new RiotApiClient(http, new RiotRateLimiter());

        var ex = await Assert.ThrowsAsync<RiotApiException>(() => client.GetMatchAsync("VN2", "VN2_123", "TEST-DUMMY-KEY"));
        Assert.Equal(1, handler.CallCount);
        Assert.Equal(RiotApiErrorKind.NotFound, ex.Kind);
    }
}
