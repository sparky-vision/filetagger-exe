namespace FileTagger;

/// <summary>
/// Control factories. Every control that has a FlatStyle uses FlatStyle.System, so Windows
/// draws it (a real BUTTON/STATIC control) instead of WinForms painting a look-alike.
/// Deliberately not used anywhere: MenuStrip, ToolStrip, StatusStrip, SplitContainer,
/// CheckedListBox, LinkLabel, PlaceholderText, owner-draw, custom colors. WinForms draws
/// all of those itself.
/// </summary>
internal static class Ui
{
    public static Button Button(string text) => new()
    {
        Text = text,
        FlatStyle = FlatStyle.System,
        AutoSize = true,
        MinimumSize = new Size(88, 0),
    };

    public static Label Label(string text, bool anchorLeft = false) => new()
    {
        Text = text,
        FlatStyle = FlatStyle.System,
        AutoSize = true,
        Anchor = anchorLeft ? AnchorStyles.Left : AnchorStyles.Left | AnchorStyles.Top,
        Margin = new Padding(3, 6, 3, 3),
    };

    public static CheckBox CheckBox(string text) => new()
    {
        Text = text,
        FlatStyle = FlatStyle.System,
        AutoSize = true,
    };

    public static RadioButton Radio(string text) => new()
    {
        Text = text,
        FlatStyle = FlatStyle.System,
        AutoSize = true,
    };

    public static GroupBox Group(string text, bool autoSize = true) => new()
    {
        Text = text,
        FlatStyle = FlatStyle.System,
        Dock = DockStyle.Fill,
        AutoSize = autoSize,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Padding = new Padding(8, 4, 8, 6),
    };

    /// <summary>An auto-sizing grid for laying out controls inside a group box.</summary>
    public static TableLayoutPanel AutoGrid(int columns) => new()
    {
        ColumnCount = columns,
        Dock = DockStyle.Fill,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
    };

    public static ListView DetailsList(bool checkBoxes) => new()
    {
        View = View.Details,
        CheckBoxes = checkBoxes,
        FullRowSelect = true,
        HideSelection = false,
        Dock = DockStyle.Fill,
        HeaderStyle = ColumnHeaderStyle.Nonclickable,
    };
}
