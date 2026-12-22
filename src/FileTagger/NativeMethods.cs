using System.Runtime.InteropServices;

namespace FileTagger;

internal static partial class NativeMethods
{
    public const int ASFW_ANY = -1;
    private const int EM_SETCUEBANNER = 0x1501;
    private const int SHCNE_ASSOCCHANGED = 0x08000000;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AllowSetForegroundWindow(int processId);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

    [LibraryImport("shell32.dll")]
    private static partial void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    /// <summary>
    /// The edit control's own grey hint text. Used instead of WinForms' PlaceholderText,
    /// which WinForms paints itself.
    /// </summary>
    public static void SetCueBanner(TextBox box, string text)
    {
        void Apply() => SendMessage(box.Handle, EM_SETCUEBANNER, 1, text);
        if (box.IsHandleCreated) Apply();
        else box.HandleCreated += (_, _) => Apply();
    }

    public static void NotifyShellAssociationsChanged() =>
        SHChangeNotify(SHCNE_ASSOCCHANGED, 0, IntPtr.Zero, IntPtr.Zero);
}
