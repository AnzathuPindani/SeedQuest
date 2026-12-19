using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace StreakUp.Core.Auth;

public sealed class AuthorizationException(string message, bool cancelled = false) : Exception(message)
{
    /// <summary>True when the user chose not to sign in, so there's nothing to report.</summary>
    public bool Cancelled { get; } = cancelled;
}

/// <summary>Proof Key for Code Exchange (RFC 7636), so an intercepted sign-in code is useless on its own.</summary>
public static class Pkce
{
    public static string NewVerifier() => Base64Url(RandomNumberGenerator.GetBytes(32));

    public static string Challenge(string verifier) => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    public static string NewState() => Base64Url(RandomNumberGenerator.GetBytes(16));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

/// <summary>
/// Receives the browser's sign-in redirect on http://127.0.0.1:{port}/, as recommended for desktop apps
/// (RFC 8252). Listens on the loopback address only, on a random free port, for a single sign-in.
/// </summary>
public sealed class LoopbackReceiver : IDisposable
{
    private const int MaxRequestBytes = 16 * 1024;
    private readonly TcpListener _listener;

    public LoopbackReceiver()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
    }

    public int Port { get; }

    public string RedirectUri => $"http://127.0.0.1:{Port}/";

    /// <summary>
    /// Waits for the redirect carrying <paramref name="expectedState"/> and returns its authorization code.
    /// Requests without a query (such as /favicon.ico) are ignored.
    /// </summary>
    public async Task<string> WaitForCodeAsync(string expectedState, string successHtml, string failureHtml, CancellationToken ct)
    {
        while (true)
        {
            using var client = await _listener.AcceptTcpClientAsync(ct);
            await using var stream = client.GetStream();
            var target = await ReadRequestTargetAsync(stream, ct);

            var queryStart = target?.IndexOf('?') ?? -1;
            if (target is null || queryStart < 0)
            {
                await RespondAsync(stream, 404, "Not Found", "", ct);
                continue;
            }

            var query = ParseQuery(target[(queryStart + 1)..]);
            if (!query.TryGetValue("state", out var state) || state != expectedState)
            {
                await RespondAsync(stream, 400, "Bad Request", failureHtml, ct);
                throw new AuthorizationException("The sign-in response didn't match this request. Please try again.");
            }

            if (query.TryGetValue("error", out var error))
            {
                await RespondAsync(stream, 200, "OK", failureHtml, ct);
                throw error == "access_denied"
                    ? new AuthorizationException("Sign-in was cancelled.", cancelled: true)
                    : new AuthorizationException($"Sign-in failed ({error}).");
            }

            if (!query.TryGetValue("code", out var code) || code.Length == 0)
            {
                await RespondAsync(stream, 400, "Bad Request", failureHtml, ct);
                throw new AuthorizationException("The sign-in response had no authorization code.");
            }

            await RespondAsync(stream, 200, "OK", successHtml, ct);
            return code;
        }
    }

    public void Dispose() => _listener.Stop();

    /// <summary>Reads the request headers and returns the target of a GET, e.g. "/?code=…&amp;state=…".</summary>
    private static async Task<string?> ReadRequestTargetAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[MaxRequestBytes];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(length), ct);
            if (read == 0) break;
            length += read;
            if (Encoding.ASCII.GetString(buffer, 0, length).Contains("\r\n\r\n", StringComparison.Ordinal)) break;
        }

        var requestLine = Encoding.ASCII.GetString(buffer, 0, length).Split("\r\n", 2)[0];
        var parts = requestLine.Split(' ');
        return parts.Length >= 2 && parts[0] == "GET" ? parts[1] : null;
    }

    private static async Task RespondAsync(NetworkStream stream, int status, string reason, string html, CancellationToken ct)
    {
        var body = Encoding.UTF8.GetBytes(html);
        var head = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status} {reason}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\n" +
            "Cache-Control: no-store\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(head, ct);
        await stream.WriteAsync(body, ct);
    }

    internal static Dictionary<string, string> ParseQuery(string query)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            var key = Uri.UnescapeDataString((eq < 0 ? pair : pair[..eq]).Replace('+', ' '));
            var value = eq < 0 ? "" : Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' '));
            result[key] = value;
        }
        return result;
    }
}
