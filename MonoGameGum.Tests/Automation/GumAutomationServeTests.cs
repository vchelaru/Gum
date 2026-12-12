using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using Gum.Automation;
using Gum.Forms;
using Gum.Forms.Controls;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Automation;

/// <summary>
/// <see cref="GumAutomationHost.Serve"/>: each HTTP POST is one script line, answered with that line's
/// result. This test thread is the game loop; a client thread sends the requests.
/// </summary>
public class GumAutomationServeTests : BaseTestClass
{
    private readonly ICursor? _originalCursor = FormsUtilities.Cursor;
    private readonly IInputReceiverKeyboard? _originalKeyboard = FormsUtilities.Keyboard;

    public override void Dispose()
    {
        if (_originalCursor != null)
        {
            FormsUtilities.SetCursor(_originalCursor);
        }
        if (_originalKeyboard != null)
        {
            FormsUtilities.SetKeyboard(_originalKeyboard);
        }
        base.Dispose();
    }

    private static GumAutomationHost Serve(Action<GumScriptResult>? onFinished = null) =>
        GumAutomationHost.Serve(port: 0, () => GumDriver.RootsOf(Gum.GumService.Default), game: null,
            parker: null, onFinished ?? (_ => { }));

    /// <summary>Posts lines one at a time on its own thread while the test thread runs the game loop.</summary>
    private sealed class LineClient
    {
        private readonly Thread _thread;
        private readonly List<JsonElement> _responses = new();
        private Exception? _error;

        public LineClient(GumAutomationHost host, params string[] lines)
        {
            Uri uri = new Uri($"http://127.0.0.1:{host.ServeEndpoint!.Port}/");
            _thread = new Thread(() =>
            {
                try
                {
                    using HttpClient client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                    foreach (string line in lines)
                    {
                        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, uri)
                        {
                            Content = new StringContent(line, Encoding.UTF8),
                        };
                        using HttpResponseMessage response = client.Send(request);
                        using StreamReader reader = new StreamReader(response.Content.ReadAsStream());
                        _responses.Add(JsonDocument.Parse(reader.ReadToEnd()).RootElement.Clone());
                    }
                }
                catch (Exception exception)
                {
                    _error = exception;
                }
            }) { IsBackground = true };
            _thread.Start();
        }

        /// <summary>Waits for every response and returns them in order.</summary>
        public List<JsonElement> Responses()
        {
            _thread.Join(TimeSpan.FromSeconds(10)).ShouldBeTrue("the client did not get every response");
            _error.ShouldBeNull();
            return _responses;
        }
    }

    private static void RunGameLoop(GumAutomationHost host, Func<bool>? crashWhen = null)
    {
        TimeSpan step = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / 60);
        TimeSpan total = TimeSpan.Zero;
        for (int frame = 0; frame < 500 && !host.IsFinished; frame++)
        {
            host.BeforeUpdate();
            if (host.IsFinished)
            {
                break;
            }
            if (crashWhen?.Invoke() == true)
            {
                host.OnUnhandledException(null, new UnhandledExceptionEventArgs(
                    new InvalidOperationException("enemy list was null"), isTerminating: true));
                break;
            }
            total += step;
            Gum.GumService.Default.Update(new GameTime(total, step));
        }
    }

    [Fact]
    public void Serve_EachPostedLine_AnswersItsResultAndOnlyQuitEndsTheSession()
    {
        Button button = new Button { Name = "OkButton" };
        button.AddToRoot();
        int clicks = 0;
        button.Click += (_, _) => clicks++;
        GumScriptResult? finished = null;
        GumAutomationHost host = Serve(result => finished = result);

        LineClient client = new LineClient(host,
            """{"cmd":"click","target":"OkButton"}""",
            """{"cmd":"assert","target":"OkButton","property":"Name","equals":"Wrong"}""",
            """{"cmd":"click", nope""",
            """{"cmd":"assert","target":"OkButton","property":"Name","equals":"OkButton"}""",
            """{"cmd":"quit"}""");
        RunGameLoop(host);
        List<JsonElement> responses = client.Responses();

        responses[0].GetProperty("ok").GetBoolean().ShouldBeTrue(responses[0].ToString());
        clicks.ShouldBe(1);
        responses[1].GetProperty("ok").GetBoolean().ShouldBeFalse();
        responses[1].GetProperty("error").GetString().ShouldBe("OkButton.Name is OkButton, expected \"Wrong\".");
        responses[2].GetProperty("ok").GetBoolean().ShouldBeFalse();
        responses[2].GetProperty("error").GetString().ShouldNotBeNull().ShouldStartWith("Invalid JSON");
        responses[3].GetProperty("ok").GetBoolean().ShouldBeTrue(responses[3].ToString());
        responses[3].GetProperty("value").GetString().ShouldBe("OkButton");
        responses[4].GetProperty("ok").GetBoolean().ShouldBeTrue();
        // Failed lines do not fail the session: quitting passes, so the exit code is 0.
        GumScriptResult result = host.Result.ShouldNotBeNull();
        finished.ShouldBeSameAs(result);
        result.Passed.ShouldBeTrue(result.ToString());
    }

    [Fact]
    public void Serve_UntilAndAssertByText_RunLikeScriptLines()
    {
        new Button { Text = "New Game" }.AddToRoot();
        GumAutomationHost host = Serve();

        LineClient client = new LineClient(host,
            """{"cmd":"until","text":"New Game","visible":true,"within":5}""",
            """{"cmd":"assert","text":"New Game","property":"Text","equals":"New Game"}""",
            """{"cmd":"quit"}""");
        RunGameLoop(host);
        List<JsonElement> responses = client.Responses();

        responses[0].GetProperty("ok").GetBoolean().ShouldBeTrue(responses[0].ToString());
        responses[1].GetProperty("ok").GetBoolean().ShouldBeTrue(responses[1].ToString());
        responses[1].GetProperty("value").GetString().ShouldBe("New Game");
    }

    [Fact]
    public void Serve_PortZero_ListensOnLoopbackOnlyOnAFreePort()
    {
        GumAutomationHost host = Serve();
        try
        {
            IPEndPoint endpoint = host.ServeEndpoint.ShouldNotBeNull();
            endpoint.Address.ShouldBe(IPAddress.Loopback);
            endpoint.Port.ShouldBeGreaterThan(0);
        }
        finally
        {
            LineClient client = new LineClient(host, """{"cmd":"quit"}""");
            RunGameLoop(host);
            client.Responses();
        }
    }

    [Fact]
    public void Serve_BadRequests_AnswerAnErrorStatusAndKeepTheSession()
    {
        GumAutomationHost host = Serve();
        int port = host.ServeEndpoint!.Port;
        List<string> statusLines = new();
        Thread client = new Thread(() =>
        {
            statusLines.Add(SendRaw(port, "POST / HTTP/1.1\r\nContent-Length: -1\r\n\r\n"));
            statusLines.Add(SendRaw(port, "POST / HTTP/1.1\r\nContent-Length: 2000000000\r\n\r\n"));
            statusLines.Add(SendRaw(port, "GET / HTTP/1.1\r\n\r\n"));
            statusLines.Add(SendRaw(port, "POST / HTTP/1.1\r\nContent-Length: 14\r\n\r\n{\"cmd\":\"quit\"}"));
        }) { IsBackground = true };
        client.Start();

        RunGameLoop(host);

        client.Join(TimeSpan.FromSeconds(10)).ShouldBeTrue("the client did not get every response");
        statusLines.ShouldBe(new[]
        {
            "HTTP/1.1 400 Bad Request",
            "HTTP/1.1 400 Bad Request",
            "HTTP/1.1 405 Method Not Allowed",
            "HTTP/1.1 200 OK",
        });
        host.Result.ShouldNotBeNull().Passed.ShouldBeTrue();
    }

    /// <summary>Sends <paramref name="request"/> as-is and returns the response's status line.</summary>
    private static string SendRaw(int port, string request)
    {
        using System.Net.Sockets.TcpClient tcp = new System.Net.Sockets.TcpClient();
        tcp.Connect(IPAddress.Loopback, port);
        System.Net.Sockets.NetworkStream stream = tcp.GetStream();
        stream.ReadTimeout = 10_000;
        byte[] bytes = Encoding.ASCII.GetBytes(request);
        stream.Write(bytes, 0, bytes.Length);
        using StreamReader reader = new StreamReader(stream);
        return reader.ReadLine() ?? "";
    }

    [Fact]
    public void Serve_GameThrowsDuringAServedFrame_AnswersTheRequestWithTheFailureAndEnds()
    {
        GumScriptResult? finished = null;
        GumAutomationHost host = Serve(result => finished = result);

        LineClient client = new LineClient(host, """{"cmd":"step","frames":5}""");
        RunGameLoop(host, crashWhen: () => host.Driver.FrameCount == 2);
        List<JsonElement> responses = client.Responses();

        responses[0].GetProperty("ok").GetBoolean().ShouldBeFalse();
        responses[0].GetProperty("error").GetString().ShouldNotBeNull().ShouldContain("enemy list was null");
        GumScriptResult result = host.Result.ShouldNotBeNull();
        finished.ShouldBeSameAs(result);
        result.Passed.ShouldBeFalse();
    }
}
