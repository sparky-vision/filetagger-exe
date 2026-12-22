using System.ComponentModel;

namespace FileTagger;

/// <summary>
/// A plain native edit control that keeps a few keys for itself:
/// Tab/Shift+Tab when there's a word to complete, Esc when there's text to clear, Up/Down for history.
/// Otherwise those keys behave as usual (Tab moves to the next control, Esc closes).
/// Only key handling is changed; Windows still draws the control.
/// </summary>
internal sealed class CommandBox : TextBox
{
    /// <summary>Asked whether Tab (or Shift+Tab when the argument is true) should complete rather than move focus.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<bool, bool>? WantsTab { get; set; }

    protected override bool IsInputKey(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        var mods = keyData & Keys.Modifiers;
        if (key == Keys.Tab && (mods == Keys.None || mods == Keys.Shift))
            return WantsTab?.Invoke(mods == Keys.Shift) ?? false;
        if (key == Keys.Escape && mods == Keys.None)
            return TextLength > 0;
        if ((key == Keys.Up || key == Keys.Down) && mods == Keys.None)
            return true;
        return base.IsInputKey(keyData);
    }
}
