using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Connectors;

/// <summary>A source could not be reached, refused the credentials or answered something unexpected.</summary>
public sealed class ConnectorException(string message, Exception inner = null) : Exception(message, inner);

/// <summary>A task as read in the source.</summary>
public sealed record RemoteTask(
    string ExternalId,
    string Title,
    string Notes,
    bool Completed,
    bool Urgent,
    DateOnly? DueDate,
    string ExternalUrl,
    string Detail,
    string ExternalType);

/// <summary>A list of the source, with its number of open tasks.</summary>
public sealed record RemoteList(string Id, string Name, int OpenCount);

internal static class Http
{
    public static async Task<(int Status, string Body)> SendAsync(
        HttpClient http,
        HttpMethod method,
        Uri uri,
        AuthenticationHeaderValue authorization,
        string source,
        HttpContent content = null,
        CancellationToken cancellationToken = default)
    {
        using HttpRequestMessage request = new(method, uri) { Content = content };
        request.Headers.Authorization = authorization;
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        try
        {
            using HttpResponseMessage response = await http.SendAsync(request, cancellationToken);
            string body = await response.Content.ReadAsStringAsync(cancellationToken);
            return ((int)response.StatusCode, body);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new ConnectorException($"{source} cannot be reached: {exception.Message}", exception);
        }
    }

    public static JsonNode TryParse(string text)
    {
        try
        {
            return string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    public static string Truncate(string text) => text != null && text.Length > 200 ? text[..200] + "…" : text;

    public static Uri Combine(string baseUrl, string relative) => new(baseUrl.TrimEnd('/') + "/" + relative.TrimStart('/'));
}
