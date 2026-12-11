namespace SunamoAI;

/// <summary>
/// Outcome of one question sent to the sunamo.cz Claude proxy: the answer, or the reason why there is none.
/// </summary>
/// <param name="Text">The answer of the AI; null when the question failed.</param>
/// <param name="StatusCode">The HTTP status of the response; 0 when no response arrived (network error, timeout).</param>
/// <param name="Error">What the server or the network reported; null when the question passed.</param>
public sealed record ClaudeProxyAnswer(string? Text, int StatusCode, string? Error)
{
    /// <summary>
    /// True when the AI answered.
    /// </summary>
    public bool IsSuccess => Text != null;
}
