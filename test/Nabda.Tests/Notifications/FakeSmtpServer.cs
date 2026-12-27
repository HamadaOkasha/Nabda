using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace Nabda.Tests.Notifications;

/// <summary>An SMTP server on the loopback address that takes one message and offers no TLS.</summary>
public sealed class FakeSmtpServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly StringBuilder _received = new();

    public FakeSmtpServer()
    {
        _listener.Start();
        Session = RunAsync();
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>Everything the client sent.</summary>
    public string Received
    {
        get
        {
            lock (_received)
            {
                return _received.ToString();
            }
        }
    }

    public Task Session { get; }

    private async Task RunAsync()
    {
        using var client = await _listener.AcceptTcpClientAsync();
        using var reader = new StreamReader(client.GetStream(), Encoding.ASCII);
        await using var writer = new StreamWriter(client.GetStream(), Encoding.ASCII) { NewLine = "\r\n", AutoFlush = true };

        await writer.WriteLineAsync("220 localhost");

        var inData = false;
        while (await reader.ReadLineAsync() is { } line)
        {
            lock (_received)
            {
                _received.AppendLine(line);
            }

            if (inData)
            {
                if (line == ".")
                {
                    inData = false;
                    await writer.WriteLineAsync("250 OK");
                }
            }
            else if (line.StartsWith("DATA"))
            {
                inData = true;
                await writer.WriteLineAsync("354 Go on");
            }
            else if (line.StartsWith("QUIT"))
            {
                await writer.WriteLineAsync("221 Bye");
                return;
            }
            else
            {
                await writer.WriteLineAsync("250 OK");
            }
        }
    }

    public void Dispose()
    {
        _listener.Stop();
    }
}
