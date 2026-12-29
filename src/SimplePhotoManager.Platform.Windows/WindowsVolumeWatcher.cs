using Microsoft.Win32.SafeHandles;
using SimplePhotoManager.SharedKernel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SimplePhotoManager.Platform.Windows;

/// <summary>
/// Watches memory cards by listing the drives once per second after <see cref="Start"/>, and ejects them on request.
/// </summary>
/// <remarks>
/// The eject calls Win32 through source-generated <see cref="LibraryImportAttribute"/> stubs, without COM, so it
/// still works when the app is trimmed.
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsVolumeWatcher : IVolumeWatcher
{
    /// <summary>Read access to the volume.</summary>
    private const uint _GenericRead = 0x80000000;

    /// <summary>Write access to the volume, needed to lock and dismount it; no data is written.</summary>
    private const uint _GenericWrite = 0x40000000;

    /// <summary>Other handles may read meanwhile.</summary>
    private const uint _FileShareRead = 0x1;

    /// <summary>Other handles may write meanwhile.</summary>
    private const uint _FileShareWrite = 0x2;

    /// <summary>Opens only a device that exists.</summary>
    private const uint _OpenExisting = 3;

    /// <summary>FSCTL_LOCK_VOLUME: no other handle may use the volume.</summary>
    private const uint _FsctlLockVolume = 0x00090018;

    /// <summary>FSCTL_UNLOCK_VOLUME: undoes the lock.</summary>
    private const uint _FsctlUnlockVolume = 0x0009001C;

    /// <summary>FSCTL_DISMOUNT_VOLUME: the file system lets go of the volume.</summary>
    private const uint _FsctlDismountVolume = 0x00090020;

    /// <summary>IOCTL_STORAGE_MEDIA_REMOVAL: allows or prevents removing the media.</summary>
    private const uint _IoctlStorageMediaRemoval = 0x002D4804;

    /// <summary>IOCTL_STORAGE_EJECT_MEDIA: ejects the media.</summary>
    private const uint _IoctlStorageEjectMedia = 0x002D4808;

    /// <summary>How many times the lock is tried.</summary>
    private const int _LockAttempts = 5;

    private static readonly TimeSpan _Interval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _LockRetryDelay = TimeSpan.FromMilliseconds(200);

    private readonly TimeProvider _timeProvider;
    private readonly Lock _gate = new();
    private ITimer? _timer;
    private IReadOnlyList<RemovableVolume> _current = [];
    private int _checking;
    private bool _disposed;

    /// <summary>
    /// Creates a watcher that has not started yet.
    /// </summary>
    /// <param name="timeProvider">The clock that drives the once-per-second check.</param>
    public WindowsVolumeWatcher(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    /// <inheritdoc/>
    public IReadOnlyList<RemovableVolume> Current => Volatile.Read(ref _current);

    /// <inheritdoc/>
    /// <remarks>Raised on a thread-pool thread.</remarks>
    public event EventHandler? Changed;

    /// <inheritdoc/>
    /// <remarks>The first check runs right away on a background thread. Calling it again does nothing.</remarks>
    public void Start()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _timer ??= _timeProvider.CreateTimer(_ => _Check(), null, TimeSpan.Zero, _Interval);
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Runs on a background thread. The volume is locked, dismounted, allowed to be removed and ejected; nothing is
    /// written to it. Once the card is gone, the once-per-second check raises <see cref="Changed"/>.
    /// </remarks>
    public Task<bool> EjectAsync(string rootPath, CancellationToken cancellationToken = default) =>
        Task.Run(() => _Eject(rootPath, cancellationToken), cancellationToken);

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _timer?.Dispose();
            _timer = null;
        }
    }

    /// <summary>
    /// Ejects a volume like "Safely remove": lock, dismount, allow removal, eject.
    /// </summary>
    /// <param name="rootPath">The root folder of the card, such as <c>E:\</c>.</param>
    /// <param name="cancellationToken">A token that stops the lock retries.</param>
    /// <returns><see langword="true"/> when every step succeeded; otherwise <see langword="false"/>.</returns>
    private static bool _Eject(string rootPath, CancellationToken cancellationToken)
    {
        var devicePath = _DevicePath(rootPath);
        if (devicePath is null)
        {
            return false;
        }

        using var handle = CreateFileW(
            devicePath,
            _GenericRead | _GenericWrite,
            _FileShareRead | _FileShareWrite,
            IntPtr.Zero,
            _OpenExisting,
            0,
            IntPtr.Zero);
        if (handle.IsInvalid)
        {
            return false;
        }

        var locked = false;
        try
        {
            locked = _Lock(handle, cancellationToken);
            if (!locked || !_Control(handle, _FsctlDismountVolume, IntPtr.Zero, 0))
            {
                return false;
            }

            // PREVENT_MEDIA_REMOVAL is one byte; 0 lets the media be removed.
            var allowRemoval = Marshal.AllocHGlobal(1);
            try
            {
                Marshal.WriteByte(allowRemoval, 0);
                if (!_Control(handle, _IoctlStorageMediaRemoval, allowRemoval, 1))
                {
                    return false;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(allowRemoval);
            }

            if (!_Control(handle, _IoctlStorageEjectMedia, IntPtr.Zero, 0))
            {
                return false;
            }

            // The volume is gone; there is nothing left to unlock.
            locked = false;
            return true;
        }
        finally
        {
            if (locked)
            {
                _Control(handle, _FsctlUnlockVolume, IntPtr.Zero, 0);
            }
        }
    }

    /// <summary>
    /// Locks a volume, trying again a few times because another program may let go of it shortly.
    /// </summary>
    /// <param name="handle">The open volume.</param>
    /// <param name="cancellationToken">A token that stops the retries.</param>
    /// <returns><see langword="true"/> when the volume is locked.</returns>
    private static bool _Lock(SafeFileHandle handle, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < _LockAttempts; attempt++)
        {
            if (_Control(handle, _FsctlLockVolume, IntPtr.Zero, 0))
            {
                return true;
            }

            if (attempt < _LockAttempts - 1 && cancellationToken.WaitHandle.WaitOne(_LockRetryDelay))
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// Sends a control code with no output to an open volume.
    /// </summary>
    /// <param name="handle">The open volume.</param>
    /// <param name="code">The control code.</param>
    /// <param name="input">The input buffer; <see cref="IntPtr.Zero"/> for none.</param>
    /// <param name="inputSize">The size of <paramref name="input"/> in bytes.</param>
    /// <returns><see langword="true"/> when the call succeeded.</returns>
    private static bool _Control(SafeFileHandle handle, uint code, IntPtr input, uint inputSize) =>
        DeviceIoControl(handle, code, input, inputSize, IntPtr.Zero, 0, out _, IntPtr.Zero);

    /// <summary>
    /// Builds the device path of the drive that holds a folder.
    /// </summary>
    /// <param name="rootPath">The root folder of the card.</param>
    /// <returns>For example <c>\\.\E:</c>, or <see langword="null"/> when the path has no drive letter.</returns>
    private static string? _DevicePath(string rootPath)
    {
        if (string.IsNullOrWhiteSpace(rootPath))
        {
            return null;
        }

        string? root;
        try
        {
            root = Path.GetPathRoot(rootPath);
        }
        catch (ArgumentException)
        {
            return null;
        }

        return root is { Length: >= 2 } && char.IsAsciiLetter(root[0]) && root[1] == ':'
            ? $@"\\.\{char.ToUpperInvariant(root[0])}:"
            : null;
    }

    /// <summary>
    /// Opens a device or a file.
    /// </summary>
    /// <param name="fileName">The device path, such as <c>\\.\E:</c>.</param>
    /// <param name="desiredAccess">The access asked for.</param>
    /// <param name="shareMode">What other handles may do meanwhile.</param>
    /// <param name="securityAttributes">Unused; always <see cref="IntPtr.Zero"/>.</param>
    /// <param name="creationDisposition">How to open; here only existing devices.</param>
    /// <param name="flagsAndAttributes">Unused; always 0.</param>
    /// <param name="templateFile">Unused; always <see cref="IntPtr.Zero"/>.</param>
    /// <returns>The handle; invalid when the device could not be opened.</returns>
    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFileW(
        string fileName,
        uint desiredAccess,
        uint shareMode,
        IntPtr securityAttributes,
        uint creationDisposition,
        uint flagsAndAttributes,
        IntPtr templateFile);

    /// <summary>
    /// Sends a control code to a device.
    /// </summary>
    /// <param name="device">The open device.</param>
    /// <param name="ioControlCode">The control code.</param>
    /// <param name="inBuffer">The input buffer.</param>
    /// <param name="inBufferSize">The size of the input buffer in bytes.</param>
    /// <param name="outBuffer">The output buffer.</param>
    /// <param name="outBufferSize">The size of the output buffer in bytes.</param>
    /// <param name="bytesReturned">The number of bytes written to the output buffer.</param>
    /// <param name="overlapped">Unused; always <see cref="IntPtr.Zero"/>.</param>
    /// <returns><see langword="true"/> when the call succeeded.</returns>
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeviceIoControl(
        SafeFileHandle device,
        uint ioControlCode,
        IntPtr inBuffer,
        uint inBufferSize,
        IntPtr outBuffer,
        uint outBufferSize,
        out uint bytesReturned,
        IntPtr overlapped);

    /// <summary>
    /// Lists the cards and raises <see cref="Changed"/> when the list differs from the last one.
    /// </summary>
    private void _Check()
    {
        // A slow drive can make one check last longer than the interval; skip the tick rather than overlap.
        if (Interlocked.Exchange(ref _checking, 1) == 1)
        {
            return;
        }

        try
        {
            var cards = CardDrives.List();
            if (Volatile.Read(ref _disposed) || cards.SequenceEqual(Current))
            {
                return;
            }

            Volatile.Write(ref _current, cards);
            Changed?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            Volatile.Write(ref _checking, 0);
        }
    }
}
