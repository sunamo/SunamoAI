namespace SunamoAI.Tests;

using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;

public class ClaudeProxyServiceTests
{
    private sealed class FixedResponseHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    [Fact]
    public async Task AskWithTokenAsync_ResultObject_ReturnsTextAndSendsBearer()
    {
        var handler = new FixedResponseHandler(HttpStatusCode.OK, "{\"result\":\"ahoj\"}");
        var service = new ClaudeProxyService(new HttpClient(handler), NullLogger.Instance);

        var answer = await service.AskWithTokenAsync("prompt", "token-1");

        Assert.True(answer.IsSuccess);
        Assert.Equal("ahoj", answer.Text);
        Assert.Equal("Bearer", handler.LastRequest!.Headers.Authorization!.Scheme);
        Assert.Equal("token-1", handler.LastRequest.Headers.Authorization.Parameter);
    }

    [Fact]
    public async Task AskWithTokenAsync_LimitReached_ReturnsStatusAndServerReason()
    {
        var handler = new FixedResponseHandler((HttpStatusCode)429, "{\"error\":\"AI limit reached: 5 requests per day for ask.\",\"code\":\"ai-limit-reached\"}");
        var service = new ClaudeProxyService(new HttpClient(handler), NullLogger.Instance);

        var answer = await service.AskWithTokenAsync("prompt", "token-1");

        Assert.False(answer.IsSuccess);
        Assert.Equal(429, answer.StatusCode);
        Assert.Equal("AI limit reached: 5 requests per day for ask.", answer.Error);
    }

    [Fact]
    public async Task AskWithTokenAsync_UnauthorizedWithoutBody_ReturnsStatus()
    {
        var handler = new FixedResponseHandler(HttpStatusCode.Unauthorized, "");
        var service = new ClaudeProxyService(new HttpClient(handler), NullLogger.Instance);

        var answer = await service.AskWithTokenAsync("prompt", "expired");

        Assert.False(answer.IsSuccess);
        Assert.Equal(401, answer.StatusCode);
        Assert.Equal("HTTP 401", answer.Error);
    }
}
