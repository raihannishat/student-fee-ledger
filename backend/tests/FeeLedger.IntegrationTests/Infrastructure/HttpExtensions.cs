using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FeeLedger.IntegrationTests.Infrastructure;

public static class HttpExtensions
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<(int Status, JsonNode? Body)> SendJsonAsync(
        this HttpClient client, HttpMethod method, string url, object? body = null,
        IDictionary<string, string>? headers = null)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null) request.Content = JsonContent.Create(body, options: Json);
        foreach (var (key, value) in headers ?? new Dictionary<string, string>())
            request.Headers.Add(key, value);

        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        return ((int)response.StatusCode, string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text));
    }

    public static Task<(int Status, JsonNode? Body)> PostJsonAsync(this HttpClient client, string url, object body,
        IDictionary<string, string>? headers = null) =>
        client.SendJsonAsync(HttpMethod.Post, url, body, headers);

    public static Task<(int Status, JsonNode? Body)> GetJsonAsync(this HttpClient client, string url) =>
        client.SendJsonAsync(HttpMethod.Get, url);
}
