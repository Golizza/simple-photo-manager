using Microsoft.Win32;
using SimplePhotoManager.SharedKernel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SimplePhotoManager.Platform.Windows;

/// <summary>
/// Registers the app in "Open with" and in the default apps of Windows, under <c>HKEY_CURRENT_USER</c> only.
/// </summary>
/// <remarks>
/// Every key and value written here has a fixed name, so <see cref="Unregister"/> can find and remove all of them
/// without a record of what was written. Keys shared with other apps (the <c>.jpg</c> key, <c>OpenWithProgids</c>,
/// <c>RegisteredApplications</c>) only lose the value of this app.
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class WindowsFileAssociations : IFileAssociations
{
    /// <summary>
    /// The extensions the app registers for: every viewable format of REQ §4.2.
    /// </summary>
    internal static readonly string[] Extensions =
    [
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp", ".tif", ".tiff", ".heic", ".heif", ".hif",
        ".cr2", ".cr3", ".arw", ".nef", ".nrw", ".raf", ".orf", ".rw2", ".pef", ".srw", ".dng",
    ];

    /// <summary>
    /// The name of the app in "Open with", in the default apps list and in <c>RegisteredApplications</c>.
    /// </summary>
    internal const string AppName = "Simple Photo Manager";

    private const string _ProgId = "SimplePhotoManager.Image";
    private const string _ExeName = "SimplePhotoManager.exe";
    private const string _ClassesKey = @"Software\Classes";
    private const string _ProgIdKey = _ClassesKey + @"\" + _ProgId;
    private const string _ApplicationKey = _ClassesKey + @"\Applications\" + _ExeName;
    private const string _AppKey = @"Software\SimplePhotoManager";
    private const string _CapabilitiesKey = _AppKey + @"\Capabilities";
    private const string _RegisteredApplicationsKey = @"Software\RegisteredApplications";
    private const string _OpenWithProgIds = "OpenWithProgids";
    private const string _Description = "View, import and edit photos.";

    // Tells Explorer that file associations changed, so "Open with" shows the change without a restart.
    private const int _ShcneAssocChanged = 0x08000000;
    private const uint _ShcnfIdList = 0x0000;

    /// <inheritdoc/>
    /// <remarks>
    /// Writes a ProgID, an <c>Applications</c> entry, the capabilities of the app and <c>OpenWithProgids</c> of
    /// every extension. The command passes the photo path quoted, so spaces and Vietnamese letters arrive intact.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The path of the running executable is not known.</exception>
    public void Register()
    {
        var exePath = Environment.ProcessPath
            ?? throw new InvalidOperationException("The path of the running executable is not known.");
        var command = $"\"{exePath}\" \"%1\"";
        var icon = $"\"{exePath}\",0";
        var root = Registry.CurrentUser;

        using (var progId = root.CreateSubKey(_ProgIdKey))
        {
            progId.SetValue(string.Empty, AppName);
            progId.SetValue("FriendlyTypeName", AppName);
            _WriteDefault(progId, "DefaultIcon", icon);
            _WriteDefault(progId, @"shell\open\command", command);
        }

        using (var application = root.CreateSubKey(_ApplicationKey))
        {
            application.SetValue("FriendlyAppName", AppName);
            _WriteDefault(application, "DefaultIcon", icon);
            _WriteDefault(application, @"shell\open\command", command);
            using var supported = application.CreateSubKey("SupportedTypes");
            foreach (var extension in Extensions)
            {
                supported.SetValue(extension, string.Empty);
            }
        }

        using (var capabilities = root.CreateSubKey(_CapabilitiesKey))
        {
            capabilities.SetValue("ApplicationName", AppName);
            capabilities.SetValue("ApplicationDescription", _Description);
            capabilities.SetValue("ApplicationIcon", icon);
            using var associations = capabilities.CreateSubKey("FileAssociations");
            foreach (var extension in Extensions)
            {
                associations.SetValue(extension, _ProgId);
            }
        }

        using (var registered = root.CreateSubKey(_RegisteredApplicationsKey))
        {
            registered.SetValue(AppName, _CapabilitiesKey);
        }

        foreach (var extension in Extensions)
        {
            using var openWith = root.CreateSubKey($@"{_ClassesKey}\{extension}\{_OpenWithProgIds}");
            openWith.SetValue(_ProgId, Array.Empty<byte>(), RegistryValueKind.None);
        }

        _NotifyExplorer();
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Removes the keys that belong to the app and only the value of the app in shared keys. A shared key left
    /// empty (no value, no subkey) is removed too, since it holds nothing for any app. Calling it when nothing is
    /// registered does nothing.
    /// </remarks>
    public void Unregister()
    {
        var root = Registry.CurrentUser;
        foreach (var extension in Extensions)
        {
            var extensionKey = $@"{_ClassesKey}\{extension}";
            _DeleteValue(root, $@"{extensionKey}\{_OpenWithProgIds}", _ProgId);
            _DeleteIfEmpty(root, $@"{extensionKey}\{_OpenWithProgIds}");
            _DeleteIfEmpty(root, extensionKey);
        }

        _DeleteValue(root, _RegisteredApplicationsKey, AppName);
        root.DeleteSubKeyTree(_CapabilitiesKey, throwOnMissingSubKey: false);
        _DeleteIfEmpty(root, _AppKey);
        root.DeleteSubKeyTree(_ApplicationKey, throwOnMissingSubKey: false);
        root.DeleteSubKeyTree(_ProgIdKey, throwOnMissingSubKey: false);
        _NotifyExplorer();
    }

    /// <summary>
    /// Creates a subkey and sets its default value.
    /// </summary>
    /// <param name="parent">The key that holds the subkey.</param>
    /// <param name="name">The path of the subkey under <paramref name="parent"/>.</param>
    /// <param name="value">The default value to set.</param>
    private static void _WriteDefault(RegistryKey parent, string name, string value)
    {
        using var key = parent.CreateSubKey(name);
        key.SetValue(string.Empty, value);
    }

    /// <summary>
    /// Deletes one value of a key; a missing key or value is not an error.
    /// </summary>
    /// <param name="root">The hive that holds the key.</param>
    /// <param name="keyPath">The path of the key under <paramref name="root"/>.</param>
    /// <param name="valueName">The name of the value to delete.</param>
    private static void _DeleteValue(RegistryKey root, string keyPath, string valueName)
    {
        using var key = root.OpenSubKey(keyPath, writable: true);
        key?.DeleteValue(valueName, throwOnMissingValue: false);
    }

    /// <summary>
    /// Deletes a key when it has no value and no subkey; a missing key is not an error.
    /// </summary>
    /// <param name="root">The hive that holds the key.</param>
    /// <param name="keyPath">The path of the key under <paramref name="root"/>.</param>
    private static void _DeleteIfEmpty(RegistryKey root, string keyPath)
    {
        bool empty;
        using (var key = root.OpenSubKey(keyPath))
        {
            if (key is null)
            {
                return;
            }

            empty = key.ValueCount == 0 && key.SubKeyCount == 0;
        }

        if (empty)
        {
            root.DeleteSubKey(keyPath, throwOnMissingSubKey: false);
        }
    }

    /// <summary>
    /// Tells Explorer that file associations changed.
    /// </summary>
    private static void _NotifyExplorer() => _SHChangeNotify(_ShcneAssocChanged, _ShcnfIdList, IntPtr.Zero, IntPtr.Zero);

    /// <summary>
    /// Notifies the shell of an event (Win32 <c>SHChangeNotify</c>).
    /// </summary>
    /// <param name="eventId">The event that happened.</param>
    /// <param name="flags">The meaning of <paramref name="item1"/> and <paramref name="item2"/>.</param>
    /// <param name="item1">The first item of the event; unused here.</param>
    /// <param name="item2">The second item of the event; unused here.</param>
    [DllImport("shell32.dll", EntryPoint = "SHChangeNotify")]
    private static extern void _SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
