using System.Runtime.InteropServices;
using System.Security;
using static RibbonWin.Win32.UiNative;

namespace RibbonWin.Win32;

/// <summary>
/// Windows toast notifications through the WinRT ABI directly (Windows.UI.Notifications), so the app needs neither
/// the Windows SDK projection nor the Windows App SDK runtime. Works:
/// <list type="bullet">
/// <item>Packaged (MSIX): the notifier comes from the package identity; nothing to register.</item>
/// <item>Unpackaged: an AppUserModelID registered under HKCU\Software\Classes\AppUserModelId gives the toast its
/// name and icon (no Start-menu shortcut needed).</item>
/// </list>
/// Clicking a toast only dismisses it: activation would need a COM activator (unpackaged) or the
/// windows.toastNotificationActivation manifest extension (packaged), which RibbonWin doesn't use.
/// Every call throws (COMException and friends) on failure; the caller falls back.
/// </summary>
internal static unsafe class Toasts
{
    public const string UnpackagedAumid = "RibbonWin";

    private static readonly Guid IID_IToastNotificationManagerStatics = new("50AC103F-D235-4598-BBEF-98FE4D1A3AD4");
    private static readonly Guid IID_IToastNotificationFactory = new("04124B20-82C6-4229-B109-FD9ED4662B53");
    private static readonly Guid IID_IXmlDocument = new("F7F3A506-1E87-42D6-BCFB-B8C809FA5494");
    private static readonly Guid IID_IXmlDocumentIO = new("6CD0E74E-EE65-4489-9EBF-CA43E87BA637");

    // IInspectable has 6 slots (IUnknown 3 + GetIids, GetRuntimeClassName, GetTrustLevel); interface methods follow.
    private const int FirstMethod = 6;

    /// <summary>NotificationSetting values that mean the user or policy turned RibbonWin's toasts off.</summary>
    public enum Setting { Enabled = 0, DisabledForApplication = 1, DisabledForUser = 2, DisabledByGroupPolicy = 3, DisabledByManifest = 4 }

    public static bool IsPackaged()
    {
        uint length = 0;
        return GetCurrentPackageFullName(ref length, null) != APPMODEL_ERROR_NO_PACKAGE;
    }

    /// <summary>Registers the unpackaged AppUserModelID (name and icon shown on the toast). Idempotent.</summary>
    public static void RegisterUnpackaged(string displayName, string? iconPath)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\" + UnpackagedAumid);
        key.SetValue("DisplayName", displayName);
        if (iconPath is not null) key.SetValue("IconUri", iconPath);
    }

    /// <summary>Shows a ToastGeneric toast with a title and a body. Returns false if the user turned the toasts off.</summary>
    /// <param name="aumid">Null when packaged (the package identity is used).</param>
    public static bool Show(string? aumid, string title, string body)
    {
        var xml = "<toast><visual><binding template=\"ToastGeneric\">"
            + $"<text>{SecurityElement.Escape(title)}</text><text>{SecurityElement.Escape(body)}</text>"
            + "</binding></visual></toast>";

        nint document = 0, documentIo = 0, xmlDocument = 0, factory = 0, toast = 0, statics = 0, notifier = 0;
        try
        {
            document = Activate("Windows.Data.Xml.Dom.XmlDocument");
            documentIo = QueryInterface(document, IID_IXmlDocumentIO);
            using (var content = new HString(xml))
                Check(((delegate* unmanaged<nint, nint, int>)Slot(documentIo, 0))(documentIo, content.Handle)); // LoadXml
            xmlDocument = QueryInterface(document, IID_IXmlDocument);

            factory = Factory("Windows.UI.Notifications.ToastNotification", IID_IToastNotificationFactory);
            Check(((delegate* unmanaged<nint, nint, nint*, int>)Slot(factory, 0))(factory, xmlDocument, &toast)); // CreateToastNotification

            statics = Factory("Windows.UI.Notifications.ToastNotificationManager", IID_IToastNotificationManagerStatics);
            if (aumid is null)
                Check(((delegate* unmanaged<nint, nint*, int>)Slot(statics, 0))(statics, &notifier)); // CreateToastNotifier()
            else
                using (var id = new HString(aumid))
                    Check(((delegate* unmanaged<nint, nint, nint*, int>)Slot(statics, 1))(statics, id.Handle, &notifier)); // CreateToastNotifier(id)

            // IToastNotifier: Show, Hide, get_Setting. A failing get_Setting is not a reason to skip the toast.
            int setting;
            if (((delegate* unmanaged<nint, int*, int>)Slot(notifier, 2))(notifier, &setting) >= 0
                && (Setting)setting is Setting.DisabledForApplication or Setting.DisabledForUser or Setting.DisabledByGroupPolicy)
                return false;
            Check(((delegate* unmanaged<nint, nint, int>)Slot(notifier, 0))(notifier, toast)); // Show
            return true;
        }
        finally
        {
            foreach (var p in (ReadOnlySpan<nint>)[notifier, statics, toast, factory, xmlDocument, documentIo, document])
                if (p != 0) Marshal.Release(p);
        }
    }

    private static void* Slot(nint obj, int method) => (*(void***)obj)[FirstMethod + method];

    private static nint Activate(string className)
    {
        using var name = new HString(className);
        Check(RoActivateInstance(name.Handle, out var instance));
        return instance;
    }

    private static nint Factory(string className, Guid iid)
    {
        using var name = new HString(className);
        Check(RoGetActivationFactory(name.Handle, ref iid, out var factory));
        return factory;
    }

    private static nint QueryInterface(nint obj, Guid iid)
    {
        Check(Marshal.QueryInterface(obj, in iid, out var result));
        return result;
    }

    private static void Check(int hr)
    {
        if (hr < 0) Marshal.ThrowExceptionForHR(hr);
    }

    private readonly struct HString : IDisposable
    {
        public nint Handle { get; }

        public HString(string s)
        {
            Check(WindowsCreateString(s, (uint)s.Length, out var h));
            Handle = h;
        }

        public void Dispose()
        {
            if (Handle != 0) WindowsDeleteString(Handle);
        }
    }
}
