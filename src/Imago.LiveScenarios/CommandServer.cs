using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Imago.LiveScenarios;

/// <summary>
/// Receives commands over HTTP, only from this computer.
/// </summary>
internal sealed class CommandServer : IDisposable
{
    private const int MaxFreePortAttempts = 10;

    private readonly HttpListener _listener;

    /// <summary>
    /// Initializes a new instance of the <see cref="CommandServer"/> class and starts listening.
    /// </summary>
    /// <param name="port">The port to listen on, or null to use a free one.</param>
    /// <exception cref="InvalidOperationException">Thrown if the port cannot be used.</exception>
    public CommandServer(int? port)
    {
        // Another process can take a free port before this one listens on it, so that case tries again.
        int attempts = port == null ? MaxFreePortAttempts : 1;

        for (int i = 0; i < attempts; i++)
        {
            string url = $"http://localhost:{port ?? FindFreePort()}/";
            if (TryListen(url) is HttpListener listener)
            {
                this.Url = url;
                this._listener = listener;
                return;
            }
        }

        throw new InvalidOperationException(port == null ? "No free port was found." : $"Port {port} is already in use.");
    }

    /// <summary>
    /// Gets the address that commands are posted to.
    /// </summary>
    public string Url { get; }

    /// <summary>
    /// Blocks the current thread until a command arrives.
    /// </summary>
    /// <returns>The command, which must be answered.</returns>
    public Command WaitForCommand()
    {
        while (true)
        {
            var context = this._listener.GetContext();

            // Browsers add an Origin header to every POST. A web page must never run code here.
            if (context.Request.HttpMethod != "POST" || context.Request.Headers["Origin"] != null)
            {
                context.Response.StatusCode = (int)HttpStatusCode.Forbidden;
                context.Response.Close();
                continue;
            }

            using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
            return new Command(reader.ReadToEnd(), context.Response);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        this._listener.Close();
    }

    private static HttpListener? TryListen(string url)
    {
        var listener = new HttpListener();
        listener.Prefixes.Add(url);

        try
        {
            listener.Start();
            return listener;
        }
        catch (HttpListenerException)
        {
            // A listener that fails to start is already closed.
            return null;
        }
    }

    private static int FindFreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    /// <summary>
    /// A command that waits for its answer.
    /// </summary>
    internal sealed class Command
    {
        private readonly HttpListenerResponse _response;

        internal Command(string text, HttpListenerResponse response)
        {
            this.Text = text;
            this._response = response;
        }

        /// <summary>
        /// Gets the text of the command.
        /// </summary>
        public string Text { get; }

        /// <summary>
        /// Sends the answer to whoever sent the command.
        /// </summary>
        /// <param name="text">The text of the answer.</param>
        /// <param name="isError">Whether the command failed.</param>
        /// <param name="screenshots">The paths of the screenshots that the command captured.</param>
        public void Answer(string text, bool isError, IEnumerable<string> screenshots)
        {
            foreach (string path in screenshots)
            {
                // Headers only allow ASCII.
                this._response.AppendHeader("Screenshot", Uri.EscapeDataString(path));
            }

            this._response.StatusCode = (int)(isError ? HttpStatusCode.BadRequest : HttpStatusCode.OK);
            this._response.ContentType = "text/plain; charset=utf-8";

            try
            {
                this._response.Close(Encoding.UTF8.GetBytes(text.TrimEnd() + "\n"), willBlock: true);
            }
            catch (HttpListenerException)
            {
                // The sender stopped waiting. The next command can still run.
            }
        }
    }
}
