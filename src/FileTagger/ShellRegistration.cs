using Microsoft.Win32;

namespace FileTagger;

/// <summary>
/// Adds "Edit tags…" to the classic Explorer right-click menu for all files, for the current
/// user only (HKCU, no admin). On Windows 11 it's under "Show more options".
/// </summary>
internal static class ShellRegistration
{
    private const string KeyPath = @"Software\Classes\*\shell\FileTagger.EditTags";
    public const string VerbText = "Edit tags…";

    private static string ExePath => Environment.ProcessPath
        ?? throw new InvalidOperationException("Can't find this program's location.");

    public static bool IsRegistered
    {
        get
        {
            using var cmd = Registry.CurrentUser.OpenSubKey(KeyPath + @"\command");
            return cmd?.GetValue("") is string s && s.Contains(ExePath, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void Register()
    {
        var exe = ExePath;
        using (var verb = Registry.CurrentUser.CreateSubKey(KeyPath))
        {
            verb.SetValue("MUIVerb", VerbText);
            verb.SetValue("Icon", $"\"{exe}\",0");
            // Player: no 15-file limit on multi-selection.
            verb.SetValue("MultiSelectModel", "Player");
        }
        using (var cmd = Registry.CurrentUser.CreateSubKey(KeyPath + @"\command"))
            cmd.SetValue("", $"\"{exe}\" \"%1\"");
        NativeMethods.NotifyShellAssociationsChanged();
    }

    public static void Unregister()
    {
        Registry.CurrentUser.DeleteSubKeyTree(KeyPath, throwOnMissingSubKey: false);
        NativeMethods.NotifyShellAssociationsChanged();
    }

    public static bool RegisterInteractive(IWin32Window? owner)
    {
        try
        {
            Register();
            MessageBox.Show(owner,
                $"\"{VerbText}\" is now in the right-click menu for files.\n\n" +
                "On Windows 11, it's under \"Show more options\".\n\n" +
                $"It runs this copy of the program:\n{ExePath}\n\n" +
                "If you move the program, add it to the menu again from Settings.",
                "FileTagger", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, "Couldn't add the menu item:\n\n" + ex.Message,
                "FileTagger", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    public static bool UnregisterInteractive(IWin32Window? owner)
    {
        try
        {
            Unregister();
            MessageBox.Show(owner, $"\"{VerbText}\" has been removed from the right-click menu.",
                "FileTagger", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, "Couldn't remove the menu item:\n\n" + ex.Message,
                "FileTagger", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }
}
