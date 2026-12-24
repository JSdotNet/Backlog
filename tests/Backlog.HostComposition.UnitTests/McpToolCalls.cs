using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

using Backlog.Channel.Mcp.Extensions;

namespace Backlog.HostComposition.UnitTests;

/// <summary>One <c>tools/call</c> over a harness's real <c>/mcp</c> endpoint, and the payload
/// it answered.</summary>
internal static class McpToolCalls
{
    /// <summary>Calls tool <paramref name="name"/> and answers the response body, failing the
    /// test on a status that is not a success.</summary>
    public static async Task<string> CallToolAsync(HttpClient client, string name, object arguments, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, BacklogMcpServerRegistration.EndpointPath)
        {
            Content = JsonContent.Create(new
            {
                jsonrpc = "2.0",
                id = 1,
                method = "tools/call",
                @params = new { name, arguments }
            })
        };

        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        using var response = await client.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        Assert.True(response.IsSuccessStatusCode, $"{name} answered {(int)response.StatusCode}. Body:\n{body}");

        return body;
    }

    /// <summary>What a tool answered: its structured content or, failing that, the JSON text
    /// it carries.</summary>
    public static JsonNode Payload(string body)
    {
        var result = Parse(body)["result"]!;
        return result["structuredContent"] ?? JsonNode.Parse(result["content"]![0]!["text"]!.GetValue<string>())!;
    }

    /// <summary>A streamable HTTP answer may come as one SSE event: its data line is the JSON.</summary>
    private static JsonNode Parse(string body)
    {
        var json = body.TrimStart().StartsWith('{')
            ? body
            : body.Split('\n').Single(line => line.StartsWith("data:", StringComparison.Ordinal))["data:".Length..];

        return JsonNode.Parse(json)!;
    }
}
