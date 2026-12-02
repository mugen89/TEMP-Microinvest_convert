using MicroinvestConvert.App.Ui;
using MicroinvestConvert.Core.Formats;
using MicroinvestConvert.Core.Model;

namespace MicroinvestConvert.App.Forms;

/// <summary>
/// One side of „Други формати“ on the start window – приходи or разходи: the setups made for the
/// files of clients' own programs, a place to drop such files, and the window of the setup.
/// </summary>
internal sealed class FormatCard : TableLayoutPanel
{
    private readonly IReadOnlyList<IClientFormat> _formats;
    private readonly ComboBox _setup = Make.Combo(220);
    private readonly Label _what;
    private readonly Label _state = Make.Label("", Theme.Muted, Theme.Small);
    private readonly FlatButton _window = new("Отвори прозореца", ButtonLook.Quiet);
    private readonly FlatButton _settings = new("Настройки на формата…", ButtonLook.Quiet);

    public event Action<IClientFormat>? OpenRequested;
    public event Action<IClientFormat>? PickRequested;
    public event Action<IClientFormat, IReadOnlyList<string>>? FilesDropped;
    public event Action<IClientFormat>? SettingsRequested;

    /// <summary>Another setup was chosen in the menu.</summary>
    public event Action? SetupChanged;

    public OperationKind Kind { get; }

    /// <summary>The chosen setup; null when the side has none yet.</summary>
    public IClientFormat? Format => _formats.Count > 0 ? _formats[Math.Max(0, _setup.SelectedIndex)] : null;

    public FormatCard(OperationKind kind, IReadOnlyList<IClientFormat> formats, Func<IClientFormat, string> titleOf)
    {
        Kind = kind;
        _formats = formats;
        var palette = Palette.For(kind);
        Dock = DockStyle.Fill;
        Margin = new Padding(6);
        Padding = new Padding(16, 12, 16, 10);
        BackColor = palette.Soft;
        ColumnCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var heading = Make.Label(FormatSides.Title(kind), palette.AccentDark, Theme.Title);
        heading.Margin = new Padding(3, 0, 3, 2);
        var source = Wrapping(kind == OperationKind.Sale
            ? "Фактури и кредитни известия от програмата на клиента – по готова настройка за него."
            : "Покупки от програмата на клиента – по готова настройка за него.", Theme.Ink);

        foreach (var format in formats) _setup.Items.Add(titleOf(format));
        if (formats.Count > 0) _setup.SelectedIndex = 0;
        else _setup.Items.Add("(още няма)");
        if (formats.Count == 0) _setup.SelectedIndex = 0;
        _setup.Enabled = formats.Count > 1;
        _setup.SelectedIndexChanged += (_, _) =>
        {
            ShowWhat();
            SetupChanged?.Invoke();
        };

        _settings.Use(palette);
        _settings.Enabled = formats.Count > 0;
        _settings.Click += (_, _) => { if (Format is { } format) SettingsRequested?.Invoke(format); };
        var setupLabel = Make.Label("Настройка");
        var setup = Make.Flow(setupLabel, _setup, _settings);
        setup.Margin = new Padding(0, 6, 0, 0);

        _what = Wrapping("", Theme.Muted);

        Control middle;
        if (formats.Count > 0)
        {
            var zone = new DropZone(palette, "Пуснете файловете тук", "или", large: false, "Избери файлове…") { Margin = new Padding(3, 8, 3, 8) };
            zone.Dropped += files => { if (Format is { } format) FilesDropped?.Invoke(format, files); };
            zone.PickRequested += () => { if (Format is { } format) PickRequested?.Invoke(format); };
            middle = zone;
        }
        else
        {
            middle = Wrapping("Още няма готова настройка за разходи. Ще се появи с динамичната настройка, " +
                              "в която колоните на всеки файл се посочват от вас.", Theme.Muted);
        }

        _window.Use(palette);
        _window.Enabled = formats.Count > 0;
        _window.Click += (_, _) => { if (Format is { } format) OpenRequested?.Invoke(format); };
        _state.AutoEllipsis = true;
        _state.AutoSize = false;
        _state.Dock = DockStyle.Fill;
        _state.TextAlign = ContentAlignment.MiddleLeft;

        var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottom.Controls.Add(_state, 0, 0);
        bottom.Controls.Add(_window, 1, 0);

        Control[] rows = [heading, source, setup, _what, middle, bottom];
        RowCount = rows.Length;
        for (int i = 0; i < rows.Length; i++)
        {
            RowStyles.Add(rows[i] == middle ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            Controls.Add(rows[i], 0, i);
        }

        ShowWhat();
        Paint += (_, e) => ControlPaint.DrawBorder(e.Graphics, ClientRectangle, palette.SoftBorder, ButtonBorderStyle.Solid);
    }

    private static Label Wrapping(string text, Color ink)
    {
        var label = Make.Label(text, ink);
        label.Margin = new Padding(3, 2, 3, 2);
        label.Dock = DockStyle.Fill;
        return label;
    }

    private void ShowWhat()
    {
        _what.Text = Format is { } format ? "Файловете: " + format.Description + ". Няколко файла наведнъж стават един файл за Делта Pro." : "";
        _what.Visible = _what.Text.Length > 0;
    }

    /// <summary>The names of the setups, after their settings were saved.</summary>
    public void Rename(Func<IClientFormat, string> titleOf)
    {
        if (_formats.Count == 0) return;

        // A replaced item of a list keeps its old text in the closed box: the list is made again.
        int selected = Math.Max(0, _setup.SelectedIndex);
        _setup.Items.Clear();
        foreach (var format in _formats) _setup.Items.Add(titleOf(format));
        _setup.SelectedIndex = selected;
    }

    public void ShowState(ModuleForm? window)
    {
        bool open = window is { Batch: not null };
        _state.Text = open ? window!.Batch!.SourceNames + (window.HasUnsavedEdits ? "  · незаписани корекции" : "") : "";
        _window.Text = open ? "Покажи прозореца" : "Отвори прозореца";
    }
}

/// <summary>What the two sides of „Други формати“ are called.</summary>
internal static class FormatSides
{
    public static string Title(OperationKind kind) => kind == OperationKind.Sale ? "Приходи" : "Разходи";
}
