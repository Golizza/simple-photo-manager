using System.Buffers.Binary;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace SimplePhotoManager.App;

/// <summary>
/// Keeps one running app per data directory: the first launch holds a named lock and listens on a named pipe, a
/// later launch sends its photo path to the first one and exits.
/// </summary>
/// <remarks>
/// The names are derived from the data directory (docs/architecture.md §11), so a test build, which uses another
/// data directory, opens its own window next to the installed app.
/// </remarks>
public sealed class SingleInstance : IDisposable
{
    private const string _NamePrefix = "SimplePhotoManager-";
    private const int _ConnectTimeoutMilliseconds = 3000;
    private const int _MaxMessageBytes = 64 * 1024;
    private const int _AllowAnyProcess = -1;
    private static readonly TimeSpan _RetryDelay = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan _StopTimeout = TimeSpan.FromSeconds(1);

    private readonly string _pipeName;
    private readonly Mutex? _mutex;
    private readonly CancellationTokenSource _stop = new();
    private Task? _listening;
    private bool _disposed;

    /// <summary>
    /// Takes the lock of a data directory, or finds that another launch already holds it.
    /// </summary>
    /// <param name="dataDirectory">The data directory of the app; launches with the same directory share one window.</param>
    public SingleInstance(string dataDirectory)
    {
        var name = _NamePrefix + _Hash(dataDirectory);
        _pipeName = name;
        try
        {
            // "Local\" keeps the lock inside the signed-in session, so two users on one machine do not block each other.
            var mutex = new Mutex(initiallyOwned: true, @"Local\" + name, out var createdNew);
            if (createdNew)
            {
                _mutex = mutex;
                IsFirst = true;
            }
            else
            {
                mutex.Dispose();
            }
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
        {
            // The lock cannot be used: run on its own rather than not start at all.
            IsFirst = true;
        }
    }

    /// <summary>
    /// Gets a value indicating whether this launch holds the lock, that is, no other app is running for the same
    /// data directory.
    /// </summary>
    public bool IsFirst { get; }

    /// <summary>
    /// Starts listening for paths sent by later launches. Does nothing when this launch is not the first one or
    /// already listens.
    /// </summary>
    /// <param name="received">
    /// Called on a background thread with each path received; an empty string means the later launch had no path
    /// and the window only needs to come to the front.
    /// </param>
    /// <exception cref="ObjectDisposedException">The object is disposed.</exception>
    public void Listen(Action<string> received)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!IsFirst || _listening is not null)
        {
            return;
        }

        var token = _stop.Token;
        _listening = Task.Run(() => _ServeAsync(received, token), CancellationToken.None);
    }

    /// <summary>
    /// Sends a path to the app that is already running.
    /// </summary>
    /// <param name="path">The full path of the photo to open, or an empty string to only bring the window to the front.</param>
    /// <returns><see langword="true"/> when the running app received the path; <see langword="false"/> when it could not be reached.</returns>
    /// <exception cref="ObjectDisposedException">The object is disposed.</exception>
    public bool TrySend(string path)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var bytes = Encoding.UTF8.GetBytes(path);
        if (bytes.Length > _MaxMessageBytes)
        {
            return false;
        }

        try
        {
            if (OperatingSystem.IsWindows())
            {
                // Windows only lets the process the user just started take the foreground; hand that right on.
                _ = _AllowSetForegroundWindow(_AllowAnyProcess);
            }

            using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(_ConnectTimeoutMilliseconds);
            Span<byte> length = stackalloc byte[sizeof(int)];
            BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
            client.Write(length);
            client.Write(bytes);
            client.Flush();
            if (OperatingSystem.IsWindows())
            {
                // Wait until the running app has read everything, so closing the pipe cannot cut the message.
                client.WaitForPipeDrain();
            }

            return true;
        }
        catch (Exception exception) when (exception is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Stops listening and releases the lock, so a later launch becomes the first one.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _stop.Cancel();
        var stopped = _listening is null || _listening.Wait(_StopTimeout);
        if (stopped)
        {
            _stop.Dispose();
        }

        if (_mutex is not null)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Released from another thread than the one that took it; closing the handle frees it anyway.
            }

            _mutex.Dispose();
        }
    }

    /// <summary>
    /// Accepts later launches one after the other until <paramref name="token"/> is cancelled.
    /// </summary>
    /// <param name="received">Called with each path received.</param>
    /// <param name="token">Cancelled when the object is disposed.</param>
    /// <returns>A task that ends when listening stops.</returns>
    private async Task _ServeAsync(Action<string> received, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                string? path;
                await using (var server = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.In,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly))
                {
                    await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                    path = await _ReadAsync(server, token).ConfigureAwait(false);
                }

                if (path is not null)
                {
                    received(path);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A launch that went away mid-message, or the pipe is briefly busy: wait a little and listen again.
                try
                {
                    await Task.Delay(_RetryDelay, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    /// <summary>
    /// Reads one message: a 4-byte little-endian length, then the path in UTF-8.
    /// </summary>
    /// <param name="stream">The connected pipe.</param>
    /// <param name="token">Cancelled when the object is disposed.</param>
    /// <returns>The path, or <see langword="null"/> when the length is not valid.</returns>
    private static async Task<string?> _ReadAsync(Stream stream, CancellationToken token)
    {
        var length = new byte[sizeof(int)];
        await stream.ReadExactlyAsync(length, token).ConfigureAwait(false);
        var count = BinaryPrimitives.ReadInt32LittleEndian(length);
        if (count < 0 || count > _MaxMessageBytes)
        {
            return null;
        }

        var bytes = new byte[count];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>
    /// Builds a short name from a data directory that is the same for every spelling of the same folder.
    /// </summary>
    /// <param name="dataDirectory">The data directory.</param>
    /// <returns>32 hexadecimal characters.</returns>
    private static string _Hash(string dataDirectory)
    {
        var path = dataDirectory;
        try
        {
            path = Path.GetFullPath(dataDirectory);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // Keep the text as given; it still names the same lock for every launch that gets the same text.
        }

        path = Path.TrimEndingDirectorySeparator(path);
        // Windows folders ignore case, so "C:\Data" and "c:\data" must give the same lock.
        if (OperatingSystem.IsWindows())
        {
            path = path.ToUpperInvariant();
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(path));
        return Convert.ToHexString(hash, 0, 16);
    }

    /// <summary>
    /// Lets another process bring its window to the front (Win32 <c>AllowSetForegroundWindow</c>).
    /// </summary>
    /// <param name="processId">The process allowed, or -1 for any process.</param>
    /// <returns><see langword="true"/> when the right was handed on.</returns>
    [DllImport("user32.dll", EntryPoint = "AllowSetForegroundWindow")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool _AllowSetForegroundWindow(int processId);
}
