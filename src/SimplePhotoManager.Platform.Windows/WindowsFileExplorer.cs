using SimplePhotoManager.SharedKernel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SimplePhotoManager.Platform.Windows;

/// <summary>
/// Opens a folder, or shows a file with it chosen, in File Explorer, and opens the "Open with" box for a file.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsFileExplorer : IFileExplorer
{
    private const string _Explorer = "explorer.exe";

    /// <summary>
    /// <c>OAIF_ALLOW_REGISTRATION</c>: the box offers to always use the chosen program.
    /// </summary>
    private const int _OaifAllowRegistration = 0x1;

    /// <summary>
    /// <c>OAIF_EXEC</c>: the box opens the file with the chosen program.
    /// </summary>
    private const int _OaifExec = 0x4;

    /// <summary>
    /// The HRESULT of success.
    /// </summary>
    private const int _SOk = 0;

    /// <summary>
    /// <c>HRESULT_FROM_WIN32(ERROR_CANCELLED)</c>: the user closed the box without choosing a program.
    /// </summary>
    private const int _ErrorCancelled = unchecked((int)0x800704C7);

    /// <inheritdoc/>
    /// <remarks>
    /// Starts <c>explorer.exe</c> with the folder in quotes, or with <c>/select,"file"</c> for a file, so names with
    /// spaces or commas are kept whole. A path that is neither an existing folder nor an existing file, or a failure to
    /// start File Explorer, gives <see langword="false"/>.
    /// </remarks>
    public bool Show(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Contains('"', StringComparison.Ordinal))
        {
            return false;
        }

        string arguments;
        if (Directory.Exists(path))
        {
            arguments = "\"" + path + "\"";
        }
        else if (File.Exists(path))
        {
            arguments = "/select,\"" + path + "\"";
        }
        else
        {
            return false;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(_Explorer, arguments) { UseShellExecute = false });
            return process is not null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            // File Explorer missing or blocked by policy: the caller tells the user, the app must not crash.
            return false;
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Calls <c>SHOpenWithDialog</c> on a thread of its own in a single-threaded apartment, so the window of the app
    /// keeps answering while the box is open. A missing file or empty path gives <see langword="false"/>; the user
    /// cancelling the box counts as <see langword="true"/>. No COM is used, so this works in a trimmed build.
    /// </remarks>
    public Task<bool> OpenWithAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return Task.FromResult(false);
        }

        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var thread = new Thread(() => answer.TrySetResult(_ShowOpenWith(path))) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
        catch (Exception ex) when (ex is OutOfMemoryException or ThreadStateException or InvalidOperationException)
        {
            // A thread that cannot be started means the box cannot be shown; the caller tells the user.
            return Task.FromResult(false);
        }

        return answer.Task;
    }

    /// <summary>
    /// Shows the "Open with" box of Windows for a file and waits until the user closes it.
    /// </summary>
    /// <param name="path">The full path of an existing file.</param>
    /// <returns><see langword="true"/> when the box was shown, whether the user chose a program or cancelled.</returns>
    /// <remarks>Runs on a single-threaded apartment thread.</remarks>
    private static bool _ShowOpenWith(string path)
    {
        var file = IntPtr.Zero;
        try
        {
            file = Marshal.StringToHGlobalUni(path);
            var info = new _OpenAsInfo
            {
                File = file,
                Class = IntPtr.Zero,
                Flags = _OaifAllowRegistration | _OaifExec,
            };
            var result = SHOpenWithDialog(IntPtr.Zero, ref info);
            return result is _SOk or _ErrorCancelled;
        }
        catch (Exception ex) when (ex is OutOfMemoryException or DllNotFoundException or EntryPointNotFoundException)
        {
            // An older or stripped-down Windows without the box: the caller tells the user.
            return false;
        }
        finally
        {
            if (file != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(file);
            }
        }
    }

    /// <summary>
    /// Shows the "Open with" box of Windows.
    /// </summary>
    /// <param name="owner">The window that owns the box; <see cref="IntPtr.Zero"/> for none.</param>
    /// <param name="info">The file and the options of the box.</param>
    /// <returns>An HRESULT.</returns>
    [LibraryImport("shell32.dll")]
    private static partial int SHOpenWithDialog(IntPtr owner, ref _OpenAsInfo info);

    /// <summary>
    /// The <c>OPENASINFO</c> structure of <c>SHOpenWithDialog</c>, with its strings kept as pointers so it needs no
    /// marshalling.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct _OpenAsInfo
    {
        /// <summary>
        /// The full path of the file, as a null-terminated UTF-16 string.
        /// </summary>
        public IntPtr File;

        /// <summary>
        /// The file type, as a null-terminated UTF-16 string; <see cref="IntPtr.Zero"/> to take it from the file.
        /// </summary>
        public IntPtr Class;

        /// <summary>
        /// The <c>OAIF_…</c> options of the box.
        /// </summary>
        public int Flags;
    }
}
