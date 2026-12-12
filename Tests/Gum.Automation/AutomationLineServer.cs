using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Gum.Automation;

/// <summary>
/// The minimal HTTP/1.1 server behind <see cref="GumAutomationHost.ServeFlag"/>: listens on 127.0.0.1
/// only, takes one POST per connection whose body is one script line, and answers with that line's
/// result as JSON. A <see cref="TcpListener"/> rather than <c>HttpListener</c>: it can bind port 0 and
/// report the port it got, and on Windows it needs no http.sys URL reservation.
/// </summary>
internal sealed class AutomationLineServer : IDisposable
{
    private const int MaxHeaderBytes = 64 * 1024;
    private const int MaxBodyBytes = 1024 * 1024;
    private readonly TcpListener _listener;

    /// <summary>Starts listening on 127.0.0.1:<paramref name="port"/>; 0 picks a free port.</summary>
    public AutomationLineServer(int port)
    {
        _listener = new TcpListener(IPAddress.Loopback, port);
        _listener.Start();
        Endpoint = (IPEndPoint)_listener.LocalEndpoint;
    }

    /// <summary>The address and port the server listens on.</summary>
    public IPEndPoint Endpoint { get; }

    /// <summary>
    /// Answers requests on this thread until <paramref name="handleLine"/> returns true for "stop",
    /// then stops listening. <paramref name="handleLine"/> gets each POST body and returns the JSON response.
    /// </summary>
    public void Serve(Func<string, (string Json, bool Stop)> handleLine)
    {
        try
        {
            while (true)
            {
                using TcpClient client = _listener.AcceptTcpClient();
                NetworkStream stream = client.GetStream();
                stream.ReadTimeout = 30_000;
                string? body;
                try
                {
                    body = ReadPostBody(stream, out string? requestError);
                    if (body == null)
                    {
                        Write(stream, requestError == "method" ? "405 Method Not Allowed" : "400 Bad Request",
                            ErrorJson(requestError == "method" ? "POST one script line." : "Malformed HTTP request."));
                        continue;
                    }
                }
                catch (IOException)
                {
                    continue;
                }

                (string json, bool stop) = handleLine(body);
                try
                {
                    Write(stream, "200 OK", json);
                }
                catch (IOException)
                {
                    // The client went away; the line already ran.
                }
                if (stop)
                {
                    return;
                }
            }
        }
        finally
        {
            _listener.Stop();
        }
    }

    /// <summary>The response for one line: ok, line, and error, value or screenshot when there is one.</summary>
    public static string ToJson(LineResult line)
    {
        using MemoryStream buffer = new MemoryStream();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteBoolean("ok"u8, line.Passed);
            writer.WriteNumber("line"u8, line.LineNumber);
            if (line.Error != null)
            {
                writer.WriteString("error"u8, line.Error);
            }
            if (line.Value != null)
            {
                writer.WritePropertyName("value"u8);
                switch (line.Value)
                {
                    case bool flag: writer.WriteBooleanValue(flag); break;
                    case string text: writer.WriteStringValue(text); break;
                    case IConvertible number when number.GetTypeCode() is >= TypeCode.SByte and <= TypeCode.Decimal:
                        writer.WriteNumberValue(number.ToDouble(CultureInfo.InvariantCulture));
                        break;
                    default: writer.WriteStringValue(Convert.ToString(line.Value, CultureInfo.InvariantCulture)); break;
                }
            }
            if (line.ScreenshotPath != null)
            {
                writer.WriteString("screenshot"u8, line.ScreenshotPath);
            }
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    public void Dispose() => _listener.Stop();

    private static string ErrorJson(string message) =>
        "{\"ok\":false,\"error\":" + JsonSerializer.Serialize(message, GumScriptRunner.Options) + "}";

    /// <summary>Reads one request; returns its body, or null with "method" or "malformed" in <paramref name="error"/>.</summary>
    private static string? ReadPostBody(NetworkStream stream, out string? error)
    {
        List<byte> header = new();
        while (header.Count < 4 || header[^4] != '\r' || header[^3] != '\n' || header[^2] != '\r' || header[^1] != '\n')
        {
            int next = stream.ReadByte();
            if (next < 0 || header.Count >= MaxHeaderBytes)
            {
                error = "malformed";
                return null;
            }
            header.Add((byte)next);
        }

        string[] lines = Encoding.ASCII.GetString(header.ToArray()).Split("\r\n");
        if (!lines[0].StartsWith("POST ", StringComparison.Ordinal))
        {
            error = "method";
            return null;
        }
        int length = 0;
        foreach (string line in lines.Skip(1))
        {
            int colon = line.IndexOf(':');
            if (colon < 0)
            {
                continue;
            }
            string name = line.Substring(0, colon).Trim();
            string value = line.Substring(colon + 1).Trim();
            if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)
                && (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out length) || length > MaxBodyBytes))
            {
                error = "malformed";
                return null;
            }
            if (name.Equals("Expect", StringComparison.OrdinalIgnoreCase) && value.Equals("100-continue", StringComparison.OrdinalIgnoreCase))
            {
                byte[] proceed = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                stream.Write(proceed, 0, proceed.Length);
            }
        }

        byte[] body = new byte[length];
        int read = 0;
        while (read < length)
        {
            int count = stream.Read(body, read, length - read);
            if (count == 0)
            {
                error = "malformed";
                return null;
            }
            read += count;
        }
        error = null;
        return Encoding.UTF8.GetString(body);
    }

    private static void Write(NetworkStream stream, string status, string json)
    {
        byte[] body = Encoding.UTF8.GetBytes(json);
        byte[] head = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status}\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
        stream.Write(head, 0, head.Length);
        stream.Write(body, 0, body.Length);
    }
}
