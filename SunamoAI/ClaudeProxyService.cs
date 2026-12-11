namespace SunamoAI;

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;

// Generic HTTP client for the sunamo.cz Claude proxy (cats.sunamo.cz/Claude/Ask) with bearer auth
// via ClaudeProxyAuthService - usable by any app that has access to this proxy
// (unlike ClaudeApiService, which calls api.anthropic.com directly with an API key).
/// <summary>
/// Claude proxy service.
/// </summary>
/// <param name="httpClient">The http client.</param>
/// <param name="logger">The logger.</param>
/// <param name="authService">The auth service.</param>
/// <returns>The claude proxy service result.</returns>
public class ClaudeProxyService(HttpClient httpClient, ILogger logger, ClaudeProxyAuthService? authService = null)
{
    /// <summary>
    /// The base url.
    /// </summary>
    public static string BaseUrl = "https://cats.sunamo.cz";

    /// <summary>
    /// Ask.
    /// </summary>
    /// <param name="prompt">The prompt.</param>
    /// <returns>The ask result.</returns>
    public async Task<string?> Ask(string prompt)
    {
        try
        {
            var (response, body) = await SendAsync(prompt);

            if (response.StatusCode == HttpStatusCode.Unauthorized && authService != null)
            {
                authService.InvalidateToken();
                (response, body) = await SendAsync(prompt);
            }

            response.EnsureSuccessStatusCode();
            return ExtractProperty(body, "result") ?? (body.StartsWith("\"") ? JsonSerializer.Deserialize<string>(body) : body);
        }
        catch (Exception ex)
        {
            logger.LogError($"ClaudeProxyService.Ask failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Asks the proxy with a ready bearer token (for example one limited to the ai.ask scope) and reports why a question failed instead of hiding it.
    /// </summary>
    /// <param name="prompt">The prompt.</param>
    /// <param name="bearerToken">The token sent in the Authorization header.</param>
    /// <param name="cancellationToken">Cancels the waiting for the answer.</param>
    /// <returns>The answer, or the HTTP status and the reason of the failure.</returns>
    public async Task<ClaudeProxyAnswer> AskWithTokenAsync(string prompt, string bearerToken, CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/Claude/Ask");
            request.Content = new StringContent(JsonSerializer.Serialize(prompt), Encoding.UTF8, "application/json");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);

            using var response = await httpClient.SendAsync(request, cancellationToken);
            var body = (await response.Content.ReadAsStringAsync()).Trim();
            var status = (int)response.StatusCode;
            if (!response.IsSuccessStatusCode)
            {
                var detail = ExtractProperty(body, "error") ?? ExtractProperty(body, "message") ?? Shorten(body);
                logger.LogError($"ClaudeProxyService.AskWithTokenAsync failed: HTTP {status}: {body}");
                return new ClaudeProxyAnswer(null, status, detail.Length == 0 ? $"HTTP {status}" : detail);
            }

            var text = ExtractProperty(body, "result") ?? (body.StartsWith("\"") ? JsonSerializer.Deserialize<string>(body) : body);
            return string.IsNullOrWhiteSpace(text)
                ? new ClaudeProxyAnswer(null, status, "The proxy returned an empty answer.")
                : new ClaudeProxyAnswer(text, status, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError($"ClaudeProxyService.AskWithTokenAsync failed: {ex}");
            return new ClaudeProxyAnswer(null, 0, ex is OperationCanceledException ? "The proxy did not answer in time." : ex.Message);
        }
    }

    /// <summary>
    /// Returns the text value of a property of a JSON object body; null when the body is not such an object.
    /// </summary>
    private static string? ExtractProperty(string body, string name)
    {
        if (!body.StartsWith("{"))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String)
                {
                    return property.Value.GetString();
                }
            }
        }
        catch (JsonException)
        {
            // Not JSON after all; the caller falls back to the raw body.
        }

        return null;
    }

    /// <summary>
    /// Cuts a long error body, so a whole HTML error page does not end up in a message for the user.
    /// </summary>
    private static string Shorten(string body) => body.Length > 300 ? body.Substring(0, 300) + "…" : body;

    private async Task<(HttpResponseMessage, string)> SendAsync(string prompt)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/Claude/Ask");
        request.Content = new StringContent(JsonSerializer.Serialize(prompt), Encoding.UTF8, "application/json");

        if (authService != null)
        {
            var token = await authService.GetTokenAsync();
            if (token != null)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        var response = await httpClient.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        return (response, body);
    }
}
