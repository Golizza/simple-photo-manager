using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;
using SimplePhotoManager.SharedKernel;

namespace SimplePhotoManager.Platform.Windows;

/// <summary>
/// Moves files to the Windows Recycle Bin with the shell file operation, refusing any file the shell would delete
/// for good instead.
/// </summary>
/// <remarks>
/// The shell silently deletes a file for good when it cannot recycle it (drive without a Recycle Bin, file larger than
/// the bin, bin turned off). A progress sink watches every delete before it happens: when the shell does not plan to
/// recycle the file, the whole operation is cancelled, so no file is ever destroyed (AT-4).
/// The COM interfaces are source-generated (no built-in COM interop), so the app can be trimmed (PHOTO-6.1).
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsRecycleBin : IRecycleBin
{
    private const string _DevicePrefix = @"\\?\";

    /// <summary>The operation shows no progress window.</summary>
    private const uint _FofSilent = 0x0004;

    /// <summary>The operation does not ask "are you sure"; the app has already asked.</summary>
    private const uint _FofNoConfirmation = 0x0010;

    /// <summary>The operation keeps undo information, which sends deleted files to the Recycle Bin.</summary>
    private const uint _FofAllowUndo = 0x0040;

    /// <summary>The operation shows no error window; errors come back as results.</summary>
    private const uint _FofNoErrorUi = 0x0400;

    /// <summary>Deleted items go to the Recycle Bin.</summary>
    private const uint _FofxRecycleOnDelete = 0x00080000;

    /// <summary>The operation stops at the first failure.</summary>
    private const uint _FofxEarlyFailure = 0x00100000;

    /// <summary>Creates in-process, local and remote servers.</summary>
    private const uint _ClsctxAll = 0x17;

    private static readonly Guid _FileOperationClassId = new("3ad05575-8857-4850-9277-11b85bdb8e09");
    private static readonly Guid _ShellItemId = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");
    private static readonly Guid _FileOperationId = new("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8");

    private readonly ICardGuard _cardGuard;

    /// <summary>
    /// Creates the Recycle Bin service.
    /// </summary>
    /// <param name="cardGuard">Tells whether a path is on a memory card, where nothing may be removed (AT-2).</param>
    public WindowsRecycleBin(ICardGuard cardGuard)
    {
        _cardGuard = cardGuard;
    }

    /// <summary>
    /// The shell file operation object, used only to delete items.
    /// </summary>
    [GeneratedComInterface]
    [Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8")]
    internal partial interface _IFileOperation
    {
        /// <summary>Registers a sink that is told about each step of the operation.</summary>
        /// <param name="sink">The sink.</param>
        /// <returns>The cookie that unregisters the sink.</returns>
        uint Advise(_IFileOperationProgressSink sink);

        /// <summary>Unregisters a sink.</summary>
        /// <param name="cookie">The cookie returned by <see cref="Advise"/>.</param>
        void Unadvise(uint cookie);

        /// <summary>Sets the FOF_ and FOFX_ flags of the operation.</summary>
        /// <param name="flags">The flags.</param>
        void SetOperationFlags(uint flags);

        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <param name="message">Unused.</param>
        void SetProgressMessage(IntPtr message);

        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <param name="dialog">Unused.</param>
        void SetProgressDialog(IntPtr dialog);

        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <param name="properties">Unused.</param>
        void SetProperties(IntPtr properties);

        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <param name="owner">Unused.</param>
        void SetOwnerWindow(IntPtr owner);

        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <param name="item">Unused.</param>
        void ApplyPropertiesToItem(IntPtr item);

        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <param name="items">Unused.</param>
        void ApplyPropertiesToItems(IntPtr items);

        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <param name="item">Unused.</param>
        /// <param name="newName">Unused.</param>
        /// <param name="sink">Unused.</param>
        void RenameItem(IntPtr item, IntPtr newName, IntPtr sink);

        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <param name="items">Unused.</param>
        /// <param name="newName">Unused.</param>
        void RenameItems(IntPtr items, IntPtr newName);

        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <param name="item">Unused.</param>
        /// <param name="destination">Unused.</param>
        /// <param name="newName">Unused.</param>
        /// <param name="sink">Unused.</param>
        void MoveItem(IntPtr item, IntPtr destination, IntPtr newName, IntPtr sink);

        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <param name="items">Unused.</param>
        /// <param name="destination">Unused.</param>
        void MoveItems(IntPtr items, IntPtr destination);

        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <param name="item">Unused.</param>
        /// <param name="destination">Unused.</param>
        /// <param name="copyName">Unused.</param>
        /// <param name="sink">Unused.</param>
        void CopyItem(IntPtr item, IntPtr destination, IntPtr copyName, IntPtr sink);

        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <param name="items">Unused.</param>
        /// <param name="destination">Unused.</param>
        void CopyItems(IntPtr items, IntPtr destination);

        /// <summary>Queues the delete of one item; with the recycle flags set, it goes to the Recycle Bin.</summary>
        /// <param name="item">The shell item of the file.</param>
        /// <param name="sink">A sink for this item only; <see cref="IntPtr.Zero"/> for none.</param>
        void DeleteItem(_IShellItem item, IntPtr sink);

        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <param name="items">Unused.</param>
        void DeleteItems(IntPtr items);

        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <param name="destination">Unused.</param>
        /// <param name="attributes">Unused.</param>
        /// <param name="name">Unused.</param>
        /// <param name="templateName">Unused.</param>
        /// <param name="sink">Unused.</param>
        void NewItem(IntPtr destination, uint attributes, IntPtr name, IntPtr templateName, IntPtr sink);

        /// <summary>Runs every queued operation.</summary>
        void PerformOperations();

        /// <summary>Tells whether an operation was cancelled.</summary>
        /// <returns><see langword="true"/> when at least one operation was cancelled.</returns>
        [return: MarshalAs(UnmanagedType.Bool)]
        bool GetAnyOperationsAborted();
    }

    /// <summary>
    /// A shell item: here, always a file to delete. Only passed along, never called.
    /// </summary>
    [GeneratedComInterface]
    [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
    internal partial interface _IShellItem
    {
        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <param name="bindContext">Unused.</param>
        /// <param name="handler">Unused.</param>
        /// <param name="interfaceId">Unused.</param>
        /// <returns>Unused.</returns>
        IntPtr BindToHandler(IntPtr bindContext, ref Guid handler, ref Guid interfaceId);

        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <returns>Unused.</returns>
        IntPtr GetParent();

        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <param name="kind">Unused.</param>
        /// <returns>Unused.</returns>
        IntPtr GetDisplayName(uint kind);

        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <param name="mask">Unused.</param>
        /// <returns>Unused.</returns>
        uint GetAttributes(uint mask);

        /// <summary>Not used; kept for the layout of the interface.</summary>
        /// <param name="other">Unused.</param>
        /// <param name="hint">Unused.</param>
        /// <returns>Unused.</returns>
        int Compare(IntPtr other, uint hint);
    }

    /// <summary>
    /// Receives the steps of a shell file operation. Every method returns an HRESULT; a failure from a "Pre" method
    /// cancels that step and every step after it.
    /// </summary>
    [GeneratedComInterface]
    [Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2")]
    internal partial interface _IFileOperationProgressSink
    {
        /// <summary>Called when the operation starts.</summary>
        /// <returns>An HRESULT.</returns>
        [PreserveSig]
        int StartOperations();

        /// <summary>Called when the operation ends.</summary>
        /// <param name="result">The result of the operation.</param>
        /// <returns>An HRESULT.</returns>
        [PreserveSig]
        int FinishOperations(int result);

        /// <summary>Called before a rename.</summary>
        /// <param name="flags">The transfer flags.</param>
        /// <param name="item">The item.</param>
        /// <param name="newName">The new name.</param>
        /// <returns>An HRESULT.</returns>
        [PreserveSig]
        int PreRenameItem(uint flags, IntPtr item, IntPtr newName);

        /// <summary>Called after a rename.</summary>
        /// <param name="flags">The transfer flags.</param>
        /// <param name="item">The item.</param>
        /// <param name="newName">The new name.</param>
        /// <param name="result">The result of the rename.</param>
        /// <param name="created">The renamed item.</param>
        /// <returns>An HRESULT.</returns>
        [PreserveSig]
        int PostRenameItem(uint flags, IntPtr item, IntPtr newName, int result, IntPtr created);

        /// <summary>Called before a move.</summary>
        /// <param name="flags">The transfer flags.</param>
        /// <param name="item">The item.</param>
        /// <param name="destination">The destination folder.</param>
        /// <param name="newName">The new name.</param>
        /// <returns>An HRESULT.</returns>
        [PreserveSig]
        int PreMoveItem(uint flags, IntPtr item, IntPtr destination, IntPtr newName);

        /// <summary>Called after a move.</summary>
        /// <param name="flags">The transfer flags.</param>
        /// <param name="item">The item.</param>
        /// <param name="destination">The destination folder.</param>
        /// <param name="newName">The new name.</param>
        /// <param name="result">The result of the move.</param>
        /// <param name="created">The moved item.</param>
        /// <returns>An HRESULT.</returns>
        [PreserveSig]
        int PostMoveItem(uint flags, IntPtr item, IntPtr destination, IntPtr newName, int result, IntPtr created);

        /// <summary>Called before a copy.</summary>
        /// <param name="flags">The transfer flags.</param>
        /// <param name="item">The item.</param>
        /// <param name="destination">The destination folder.</param>
        /// <param name="newName">The new name.</param>
        /// <returns>An HRESULT.</returns>
        [PreserveSig]
        int PreCopyItem(uint flags, IntPtr item, IntPtr destination, IntPtr newName);

        /// <summary>Called after a copy.</summary>
        /// <param name="flags">The transfer flags.</param>
        /// <param name="item">The item.</param>
        /// <param name="destination">The destination folder.</param>
        /// <param name="newName">The new name.</param>
        /// <param name="result">The result of the copy.</param>
        /// <param name="created">The new copy.</param>
        /// <returns>An HRESULT.</returns>
        [PreserveSig]
        int PostCopyItem(uint flags, IntPtr item, IntPtr destination, IntPtr newName, int result, IntPtr created);

        /// <summary>Called before a delete.</summary>
        /// <param name="flags">The transfer flags; they tell whether the item will be recycled.</param>
        /// <param name="item">The item.</param>
        /// <returns>An HRESULT; a failure cancels the delete and every step after it.</returns>
        [PreserveSig]
        int PreDeleteItem(uint flags, IntPtr item);

        /// <summary>Called after a delete.</summary>
        /// <param name="flags">The transfer flags.</param>
        /// <param name="item">The item.</param>
        /// <param name="result">The result of the delete.</param>
        /// <param name="created">The item in the Recycle Bin; <see cref="IntPtr.Zero"/> when it was not recycled.</param>
        /// <returns>An HRESULT.</returns>
        [PreserveSig]
        int PostDeleteItem(uint flags, IntPtr item, int result, IntPtr created);

        /// <summary>Called before a new item is created.</summary>
        /// <param name="flags">The transfer flags.</param>
        /// <param name="destination">The destination folder.</param>
        /// <param name="newName">The new name.</param>
        /// <returns>An HRESULT.</returns>
        [PreserveSig]
        int PreNewItem(uint flags, IntPtr destination, IntPtr newName);

        /// <summary>Called after a new item is created.</summary>
        /// <param name="flags">The transfer flags.</param>
        /// <param name="destination">The destination folder.</param>
        /// <param name="newName">The new name.</param>
        /// <param name="templateName">The template name.</param>
        /// <param name="attributes">The file attributes.</param>
        /// <param name="result">The result of the creation.</param>
        /// <param name="created">The new item.</param>
        /// <returns>An HRESULT.</returns>
        [PreserveSig]
        int PostNewItem(uint flags, IntPtr destination, IntPtr newName, IntPtr templateName, uint attributes, int result, IntPtr created);

        /// <summary>Called when the progress changes.</summary>
        /// <param name="total">The total work.</param>
        /// <param name="done">The work done.</param>
        /// <returns>An HRESULT.</returns>
        [PreserveSig]
        int UpdateProgress(uint total, uint done);

        /// <summary>Called to reset the progress timer.</summary>
        /// <returns>An HRESULT.</returns>
        [PreserveSig]
        int ResetTimer();

        /// <summary>Called to pause the progress timer.</summary>
        /// <returns>An HRESULT.</returns>
        [PreserveSig]
        int PauseTimer();

        /// <summary>Called to resume the progress timer.</summary>
        /// <returns>An HRESULT.</returns>
        [PreserveSig]
        int ResumeTimer();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Only local fixed drives have a Recycle Bin. Network paths, removable drives and memory cards do not.
    /// </remarks>
    public bool IsAvailable(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || _cardGuard.IsOnCard(path))
        {
            return false;
        }

        var root = _DriveRoot(path);
        if (root is null)
        {
            return false;
        }

        try
        {
            var drive = new DriveInfo(root);
            return drive.DriveType == DriveType.Fixed && drive.IsReady;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Files that no longer exist are skipped. Every file is checked with <see cref="IsAvailable"/> first, and still
    /// being there afterwards counts as a failure.
    /// </remarks>
    /// <exception cref="IOException">
    /// Thrown when a path has no Recycle Bin, the shell would delete a file for good, or a file is still there afterwards.
    /// </exception>
    public void Send(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        foreach (var path in paths)
        {
            if (!IsAvailable(path))
            {
                throw new IOException($"This drive has no Recycle Bin: {path}");
            }
        }

        var existing = paths.Where(File.Exists).Select(Path.GetFullPath).ToList();
        if (existing.Count == 0)
        {
            return;
        }

        // The shell file operation only works in a single-threaded apartment; callers come from the thread pool.
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                _Recycle(existing);
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join();

        if (failure is COMException com)
        {
            throw new IOException("The files could not be moved to the Recycle Bin.", com);
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Throw(failure);
        }

        var left = existing.Where(File.Exists).ToList();
        if (left.Count > 0)
        {
            throw new IOException($"Not moved to the Recycle Bin: {string.Join(", ", left)}");
        }
    }

    /// <summary>
    /// Creates a shell item for a file.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <param name="bindContext">Unused; always <see cref="IntPtr.Zero"/>.</param>
    /// <param name="interfaceId">The interface asked for: <see cref="_ShellItemId"/>.</param>
    /// <param name="item">The created item.</param>
    /// <returns>An HRESULT.</returns>
    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHCreateItemFromParsingName(
        string path,
        IntPtr bindContext,
        in Guid interfaceId,
        [MarshalAs(UnmanagedType.Interface)] out _IShellItem item);

    /// <summary>
    /// Creates the shell file operation object.
    /// </summary>
    /// <param name="classId">The class: <see cref="_FileOperationClassId"/>.</param>
    /// <param name="outer">Unused; always <see cref="IntPtr.Zero"/>.</param>
    /// <param name="context">Where the object may run: <see cref="_ClsctxAll"/>.</param>
    /// <param name="interfaceId">The interface asked for: <see cref="_FileOperationId"/>.</param>
    /// <param name="operation">The created object.</param>
    /// <returns>An HRESULT.</returns>
    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(
        in Guid classId,
        IntPtr outer,
        uint context,
        in Guid interfaceId,
        [MarshalAs(UnmanagedType.Interface)] out _IFileOperation operation);

    /// <summary>
    /// Sends files to the Recycle Bin with one shell file operation. Runs on a single-threaded apartment thread.
    /// </summary>
    /// <param name="paths">The full paths of existing files.</param>
    /// <exception cref="IOException">Thrown when the shell would have deleted a file for good, or a delete failed.</exception>
    /// <exception cref="COMException">Thrown when the shell reports an error.</exception>
    private static void _Recycle(IReadOnlyList<string> paths)
    {
        Marshal.ThrowExceptionForHR(CoCreateInstance(_FileOperationClassId, IntPtr.Zero, _ClsctxAll, _FileOperationId, out var operation));
        var items = new List<_IShellItem>();
        try
        {
            operation.SetOperationFlags(
                _FofSilent | _FofNoConfirmation | _FofAllowUndo | _FofNoErrorUi | _FofxRecycleOnDelete | _FofxEarlyFailure);
            var sink = new _RecycleOnlySink();
            var cookie = operation.Advise(sink);
            try
            {
                foreach (var path in paths)
                {
                    Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path, IntPtr.Zero, _ShellItemId, out var item));
                    items.Add(item);
                    operation.DeleteItem(item, IntPtr.Zero);
                }

                try
                {
                    operation.PerformOperations();
                }
                catch (COMException) when (sink.WouldDeleteForGood)
                {
                    // The sink cancelled the operation; report the reason below instead of the generic error.
                }
            }
            finally
            {
                operation.Unadvise(cookie);
            }

            if (sink.WouldDeleteForGood)
            {
                throw new IOException("The shell would delete a file for good instead of recycling it; nothing more was deleted.");
            }

            if (sink.Failed || operation.GetAnyOperationsAborted())
            {
                throw new IOException("Moving the files to the Recycle Bin was cancelled or failed.");
            }
        }
        finally
        {
            foreach (var item in items)
            {
                _Release(item);
            }

            _Release(operation);
        }
    }

    /// <summary>
    /// Releases a COM object at once instead of waiting for the garbage collector.
    /// </summary>
    /// <param name="value">An object created through the source-generated COM interop.</param>
    private static void _Release(object value) => ((ComObject)value).FinalRelease();

    /// <summary>
    /// Finds the drive root of a path.
    /// </summary>
    /// <param name="path">The path, absolute or relative to the current folder.</param>
    /// <returns>The drive root such as <c>C:\</c>, or <see langword="null"/> for network paths and invalid paths.</returns>
    private static string? _DriveRoot(string path)
    {
        // "\\?\C:\x" is a local path in device form; drop the prefix so that the drive letter is found.
        if (path.StartsWith(_DevicePrefix, StringComparison.Ordinal))
        {
            path = path[_DevicePrefix.Length..];
        }

        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            return root is { Length: 3 } && char.IsAsciiLetter(root[0]) && root[1] == ':' ? root : null;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    /// <summary>
    /// Watches each delete of the operation and cancels the operation before a file would be deleted for good.
    /// </summary>
    [GeneratedComClass]
    internal sealed partial class _RecycleOnlySink : _IFileOperationProgressSink
    {
        /// <summary>The HRESULT that cancels the step and every step after it.</summary>
        private const int _Abort = unchecked((int)0x80004004);

        /// <summary>Set in the flags of a delete when the shell will send the item to the Recycle Bin.</summary>
        private const uint _TsfDeleteRecycleIfPossible = 0x80;

        /// <summary>
        /// Gets a value indicating whether a delete was cancelled because the shell would not have recycled the item.
        /// </summary>
        public bool WouldDeleteForGood { get; private set; }

        /// <summary>
        /// Gets a value indicating whether a delete failed or did not land in the Recycle Bin.
        /// </summary>
        public bool Failed { get; private set; }

        /// <inheritdoc/>
        public int StartOperations() => 0;

        /// <inheritdoc/>
        public int FinishOperations(int result) => 0;

        /// <inheritdoc/>
        public int PreRenameItem(uint flags, IntPtr item, IntPtr newName) => 0;

        /// <inheritdoc/>
        public int PostRenameItem(uint flags, IntPtr item, IntPtr newName, int result, IntPtr created) => 0;

        /// <inheritdoc/>
        public int PreMoveItem(uint flags, IntPtr item, IntPtr destination, IntPtr newName) => 0;

        /// <inheritdoc/>
        public int PostMoveItem(uint flags, IntPtr item, IntPtr destination, IntPtr newName, int result, IntPtr created) => 0;

        /// <inheritdoc/>
        public int PreCopyItem(uint flags, IntPtr item, IntPtr destination, IntPtr newName) => 0;

        /// <inheritdoc/>
        public int PostCopyItem(uint flags, IntPtr item, IntPtr destination, IntPtr newName, int result, IntPtr created) => 0;

        /// <inheritdoc/>
        /// <remarks>Cancels the operation when the shell does not plan to recycle the item.</remarks>
        public int PreDeleteItem(uint flags, IntPtr item)
        {
            if ((flags & _TsfDeleteRecycleIfPossible) != 0)
            {
                return 0;
            }

            WouldDeleteForGood = true;
            return _Abort;
        }

        /// <inheritdoc/>
        /// <remarks>Notes a delete that failed, or that left no item in the Recycle Bin.</remarks>
        public int PostDeleteItem(uint flags, IntPtr item, int result, IntPtr created)
        {
            if (result < 0 || created == IntPtr.Zero)
            {
                Failed = true;
            }

            return 0;
        }

        /// <inheritdoc/>
        public int PreNewItem(uint flags, IntPtr destination, IntPtr newName) => 0;

        /// <inheritdoc/>
        public int PostNewItem(uint flags, IntPtr destination, IntPtr newName, IntPtr templateName, uint attributes, int result, IntPtr created) => 0;

        /// <inheritdoc/>
        public int UpdateProgress(uint total, uint done) => 0;

        /// <inheritdoc/>
        public int ResetTimer() => 0;

        /// <inheritdoc/>
        public int PauseTimer() => 0;

        /// <inheritdoc/>
        public int ResumeTimer() => 0;
    }
}
