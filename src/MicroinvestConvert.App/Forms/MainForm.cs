using MicroinvestConvert.App.Ui;
using MicroinvestConvert.App.Updates;
using MicroinvestConvert.Core.Formats;
using MicroinvestConvert.Core.Model;
using MicroinvestConvert.Core.Source;

namespace MicroinvestConvert.App.Forms;

/// <summary>
/// The start window: one card per module – the exports of AI Accounting on one tab, the files of
/// clients' own programs („Други формати“) on another – the last files, settings and updates.
/// Every module opens in a window of its own, which belongs to this one – so the program has one
/// button on the taskbar, and minimising or closing this window takes the others with it.
/// </summary>
internal sealed class MainForm : AppForm, IHub
{
    private static readonly (OperationKind Kind, string Source, string Rule)[] Modules =
    [
        (OperationKind.Purchase, "Експорт „Покупки“ от AI Accounting",
            "Вид сделка 2, 3 или 4 – от данъчния кредит и изчисления ДДС."),
        (OperationKind.Sale, "Експорт „Продажби“ от AI Accounting",
            "Вид сделка и VIES – от колоната на дневника."),
        (OperationKind.Foreign, "Експорт „Чуждестранни“ от AI Accounting",
            "Фактури от чужбина в евро, вид сделка 1. Протоколът се въвежда в Делта Pro."),
    ];

    private readonly UpdateService _updates;
    private readonly Dictionary<OperationKind, ModuleForm> _windows = [];
    private readonly Dictionary<OperationKind, ModuleCard> _cards = [];
    private readonly Dictionary<string, ModuleForm> _formatWindows = [];   // by the Id of the format
    private readonly List<FormatCard> _formatCards = [];
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Padding = new Point(12, 5), Margin = Padding.Empty };
    private const string FormatsTab = "formats";
    private readonly MessageBar _news = new(Color.FromArgb(255, 244, 214), Theme.WarningInk);
    private readonly MessageBar _updated = new(Palette.Purchases.Soft, Theme.OkInk);
    private readonly MessageBar _database = new(Theme.ErrorBack, Theme.ErrorInk);
    private readonly Label _rates = Make.Label("");
    private readonly Label _recentTitle = Make.Label("Последни файлове", font: Theme.Heading);
    private readonly FlowLayoutPanel _recent = new()
    {
        AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown,
        WrapContents = false, Margin = Padding.Empty,
    };

    public AppState App { get; }

    // The version that ran before this one was installed; null when it was this one.
    private readonly Version? _replaced;

    public MainForm(AppState app, UpdateService updates, Version? replaced = null)
    {
        App = app;
        _updates = updates;
        _replaced = replaced;

        Text = $"{AppInfo.Name} {AppInfo.VersionText}";
        ClientSize = new Size(1080, 690);
        MinimumSize = new Size(960, 540);
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        KeyPreview = true;

        Control[] rows = [BuildHeader(), _updated, _news, _database, BuildContent(), BuildRates()];
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows.Length, Margin = Padding.Empty };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < rows.Length; i++)
        {
            root.RowStyles.Add(i == rows.Length - 2 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            root.Controls.Add(rows[i], 0, i);
        }

        Controls.Add(root);

        ExcelFiles.AcceptDrops(this, files => OpenFiles(files, null, this));
        RefreshRecent();
        RefreshRates();
        App.Rates.Changed += RefreshRates;
        EndLayout();
    }

    // ----- content -----

    private Control BuildHeader()
    {
        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Margin = Padding.Empty,
            Padding = new Padding(14, 6, 10, 6), BackColor = Theme.Surface,
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var title = Make.Label(AppInfo.Name, font: Theme.Title);
        title.Margin = new Padding(3, 3, 3, 3);
        var subtitle = Make.Label("Импорт в Microinvest Делта Pro", Theme.Muted);
        subtitle.Margin = new Padding(8, 9, 3, 3);
        subtitle.AutoSize = false;         // a narrow window cuts it, not the buttons
        subtitle.AutoEllipsis = true;
        subtitle.Dock = DockStyle.Fill;

        var settings = new FlatButton("Настройки", ButtonLook.Quiet);
        settings.Click += (_, _) => ShowSettings(this, OnlyClient());
        var deals = new FlatButton("Видове сделки", ButtonLook.Quiet);
        deals.Click += (_, _) => ShowDealTypes(this);
        var clients = new FlatButton("Фирми", ButtonLook.Quiet);
        clients.Click += (_, _) => ShowClients();
        var rates = new FlatButton("Валутни курсове", ButtonLook.Quiet);
        rates.Click += (_, _) => ShowRates();
        var update = new FlatButton("Обновяване", ButtonLook.Quiet);
        update.Click += (_, _) => ShowUpdates();
        foreach (var button in new[] { settings, deals, clients, rates, update }) button.TabStop = false;

        bar.Controls.Add(title, 0, 0);
        bar.Controls.Add(subtitle, 1, 0);
        bar.Controls.Add(Make.Flow(deals, clients, rates, settings, update), 2, 0);
        bar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1);
        };
        return bar;
    }

    private Control BuildContent()
    {
        var cards = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = Modules.Length, RowCount = 1, Margin = Padding.Empty };
        cards.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        for (int i = 0; i < Modules.Length; i++)
        {
            var (kind, source, rule) = Modules[i];
            var card = new ModuleCard(kind, source, rule);
            card.OpenRequested += () => ShowModule(kind);
            card.PickRequested += () => { if (ExcelFiles.Pick(this, source) is { } path) OpenFiles([path], kind, this); };
            card.FilesDropped += files => OpenFiles(files, kind, this);
            _cards[kind] = card;

            cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / Modules.Length));
            cards.Controls.Add(card, i, 0);
        }

        // Приходи and разходи apart, as in the other converters of the office.
        OperationKind[] sides = [OperationKind.Sale, OperationKind.Purchase];
        var formats = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = sides.Length, RowCount = 1, Margin = Padding.Empty };
        formats.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        foreach (var side in sides)
        {
            var card = new FormatCard(side, [.. ClientFormats.Of(side)], TitleOf);
            card.OpenRequested += ShowFormat;
            card.PickRequested += format => PickFormatFiles(format, this);
            card.FilesDropped += (format, files) => OpenFormatFiles(files, format, this);
            card.SettingsRequested += format => ShowFormatSettings(this, format);
            card.SetupChanged += ModuleChanged;
            _formatCards.Add(card);

            formats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / sides.Length));
            formats.Controls.Add(card);
        }

        _tabs.TabPages.Add(Tab("AI Accounting", cards));
        _tabs.TabPages.Add(Tab("Други формати", formats));
        _tabs.SelectedIndex = App.Settings.StartTab == FormatsTab ? 1 : 0;
        _tabs.SelectedIndexChanged += (_, _) =>
        {
            App.Settings.StartTab = _tabs.SelectedIndex == 1 ? FormatsTab : "";
            App.Save();
        };

        var hint = Make.Label("Може да пуснете файла и където и да е върху прозореца – видът му се разпознава сам.", Theme.Muted);
        hint.Margin = new Padding(6, 4, 3, 10);
        _recentTitle.Margin = new Padding(6, 4, 3, 4);

        var page = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty, Padding = new Padding(14, 12, 14, 10),
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        page.Controls.Add(_tabs, 0, 0);
        page.Controls.Add(hint, 0, 1);
        page.Controls.Add(_recentTitle, 0, 2);
        page.Controls.Add(_recent, 0, 3);
        return page;
    }

    private static TabPage Tab(string title, Control content)
    {
        var tab = new TabPage(title) { BackColor = Theme.Window, Padding = new Padding(2, 6, 2, 2) };
        tab.Controls.Add(content);
        return tab;
    }

    // The days there are exchange rates for. Failures of the download are not shown here.
    private Control BuildRates()
    {
        _rates.Margin = new Padding(8, 9, 3, 6);
        _rates.Cursor = Cursors.Hand;
        _rates.Click += (_, _) => ShowRates();
        var open = new FlatButton("Валутни курсове…") { TabStop = false, Margin = new Padding(3, 5, 6, 5) };
        open.Click += (_, _) => ShowRates();

        var bar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty,
            Padding = new Padding(14, 2, 10, 2), BackColor = Theme.Surface,
        };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.Controls.Add(_rates, 0, 0);
        bar.Controls.Add(open, 1, 0);
        bar.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawLine(pen, 0, 0, bar.Width, 0);
        };
        return bar;
    }

    private void RefreshRates()
    {
        if (IsDisposed) return;
        _rates.Text = App.Rates.Summary;
        _rates.ForeColor = App.Rates.IsRunning || App.Rates.Ranges.Count == 0 ? Theme.Muted : Theme.Ink;
    }

    private void RefreshRecent()
    {
        _recent.SuspendLayout();
        foreach (Control old in _recent.Controls.Cast<Control>().ToList()) old.Dispose();

        var existing = App.Settings.RecentFiles.Where(File.Exists).Take(5).ToList();
        foreach (string path in existing)
        {
            string name = Path.GetFileName(path);
            var link = new LinkLabel
            {
                Text = name + "   " + Path.GetDirectoryName(path),
                AutoSize = true, MaximumSize = new Size(LogicalToDeviceUnits(980), 0), AutoEllipsis = true,
                Margin = new Padding(8, 2, 3, 2), Font = Theme.Base, LinkArea = new LinkArea(0, name.Length),
                LinkColor = Theme.EditedInk, ActiveLinkColor = Theme.EditedInk, LinkBehavior = LinkBehavior.HoverUnderline,
                ForeColor = Theme.Muted, UseMnemonic = false,
            };
            link.LinkClicked += (_, _) => OpenFiles([path], null, this);
            _recent.Controls.Add(link);
        }

        _recentTitle.Visible = existing.Count > 0;
        FitRecent();
        _recent.ResumeLayout();
    }

    // A low window shows fewer of them: the places to drop a file come first.
    private void FitRecent()
    {
        const int RestOfWindow = 508, OneFile = 26;   // at 96 DPI
        int fit = Math.Clamp((ClientSize.Height * 96 / DeviceDpi - RestOfWindow) / OneFile, 1, 5);
        for (int i = 0; i < _recent.Controls.Count; i++) _recent.Controls[i].Visible = i < fit;
    }

    protected override void OnClientSizeChanged(EventArgs e)
    {
        base.OnClientSizeChanged(e);
        FitRecent();
    }

    // ----- modules -----

    public void ShowModule(OperationKind kind)
    {
        var window = WindowOf(kind);
        if (!window.Visible) window.Show(this);
        window.Activate();
    }

    private ModuleForm WindowOf(OperationKind kind)
    {
        if (_windows.TryGetValue(kind, out var open)) return open;

        var window = new ModuleForm(this, kind, _windows.Count);
        window.FormClosed += (_, _) =>
        {
            _windows.Remove(kind);
            ModuleChanged();
        };
        _windows[kind] = window;
        return window;
    }

    public void ShowStart()
    {
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    public void ModuleChanged()
    {
        if (IsDisposed) return;
        foreach (var (kind, card) in _cards) card.ShowState(_windows.GetValueOrDefault(kind));
        foreach (var card in _formatCards) card.ShowState(card.Format is { } format ? _formatWindows.GetValueOrDefault(format.Id) : null);
    }

    private IEnumerable<ModuleForm> AllWindows => _windows.Values.Concat(_formatWindows.Values);

    /// <summary>
    /// Opens files, each in the window of its kind; the files of a client format together, in the
    /// window of the format. <paramref name="expected"/> is the module the user pointed at; another
    /// kind is opened after a question.
    /// </summary>
    public void OpenFiles(IReadOnlyList<string> paths, OperationKind? expected, Form asker)
    {
        var opened = new HashSet<OperationKind>();
        var problems = new List<string>();
        var formats = new List<(IClientFormat Format, List<FormatFile> Files)>();

        foreach (string path in paths)
        {
            string name = Path.GetFileName(path);
            OperationBatch batch;
            Cursor.Current = Cursors.WaitCursor;
            try
            {
                var sheets = WorkbookLoader.Load(path);

                // A file of a client's program is never an export of AI Accounting.
                if (ClientFormats.Detect(sheets) is { } format)
                {
                    var group = formats.FirstOrDefault(g => g.Format == format);
                    if (group.Format == null) formats.Add(group = (format, []));
                    group.Files.Add(new FormatFile(path, sheets));
                    continue;
                }

                batch = AiReader.Read(sheets, path);
            }
            catch (ConvertException ex)
            {
                problems.Add(paths.Count > 1 ? $"{name}: {ex.Message}" : ex.Message);
                continue;
            }
            finally
            {
                Cursor.Current = Cursors.Default;
            }

            string module = batch.Kind.Title();
            if (paths.Count == 1 && expected is { } wanted && wanted != batch.Kind &&
                !Dialogs.Ask(asker, $"Това е файл за „{module}“",
                    $"Избрахте „{wanted.Title()}“, а файлът е „{batch.LayoutName}“. Да го отворя ли в „{module}“?", $"Отвори в „{module}“", "Отказ"))
                return;

            if (!opened.Add(batch.Kind)) problems.Add($"{name}: в „{module}“ вече е отворен първият от пуснатите файлове.");
            else Open(batch, path);
        }

        foreach (var (format, files) in formats)
        {
            string where = FormatTitle(format);
            bool one = files.Count == 1;
            if (expected is { } wanted && files.Count == paths.Count &&
                !Dialogs.Ask(asker, $"{(one ? "Това е файл" : "Това са файлове")} за „{where}“",
                    $"Избрахте „{wanted.Title()}“, а {(one ? "файлът е" : "файловете са")} от „Други формати“ – {format.Description}. " +
                    $"Да {(one ? "го" : "ги")} отворя ли в „{where}“?", $"Отвори в „{where}“", "Отказ"))
                return;

            if (OpenFormat(format, files, asker) is { } problem) problems.Add(problem);
        }

        if (problems.Count > 0)
            Dialogs.Warning(asker, paths.Count > 1 ? "Не всички файлове са отворени" : "Файлът не може да бъде обработен",
                string.Join("\n\n", problems));
    }

    private void Open(OperationBatch batch, string path)
    {
        var window = WindowOf(batch.Kind);
        if (!window.LeaveWork()) return;

        App.Settings.AddRecent(path);
        App.Save();
        RefreshRecent();

        window.Show(batch);
        ShowModule(batch.Kind);
    }

    // ----- client formats („Други формати“) -----

    /// <summary>A file read, before it is known what it is.</summary>
    private sealed record FormatFile(string Path, IReadOnlyList<Core.Source.SheetData> Sheets);

    private string TitleOf(IClientFormat format) => ClientFormats.Title(format, App.FormatSettingsOf(format));

    /// <summary>„Приходи · Client_1“.</summary>
    private string FormatTitle(IClientFormat format) => $"{FormatSides.Title(format.Kind)} · {TitleOf(format)}";

    private void ShowFormat(IClientFormat format)
    {
        var window = FormatWindowOf(format);
        if (!window.Visible) window.Show(this);
        window.Activate();
    }

    private ModuleForm FormatWindowOf(IClientFormat format)
    {
        if (_formatWindows.TryGetValue(format.Id, out var open)) return open;

        var window = new ModuleForm(this, format.Kind, _windows.Count + _formatWindows.Count, format);
        window.FormClosed += (_, _) =>
        {
            _formatWindows.Remove(format.Id);
            ModuleChanged();
        };
        _formatWindows[format.Id] = window;
        return window;
    }

    private void PickFormatFiles(IClientFormat format, Form asker)
    {
        var paths = ExcelFiles.PickMany(asker, "Файлове – " + FormatTitle(format));
        if (paths.Count > 0) OpenFormatFiles(paths, format, asker);
    }

    /// <summary>
    /// Opens files of a format: together they are one file for Делта Pro. When one of them cannot
    /// be read, or is not a file of the format, none is opened – a part would be easy to miss.
    /// </summary>
    public void OpenFormatFiles(IReadOnlyList<string> paths, IClientFormat format, Form asker)
    {
        var files = new List<FormatFile>();
        Cursor.Current = Cursors.WaitCursor;
        try
        {
            foreach (string path in paths)
            {
                try
                {
                    files.Add(new FormatFile(path, WorkbookLoader.Load(path)));
                }
                catch (ConvertException ex)
                {
                    Dialogs.Warning(asker, paths.Count > 1 ? "Файловете не са отворени" : "Файлът не е отворен",
                        paths.Count > 1 ? $"{Path.GetFileName(path)}: {ex.Message}" : ex.Message);
                    return;
                }
            }
        }
        finally
        {
            Cursor.Current = Cursors.Default;
        }

        if (OpenFormat(format, files, asker) is { } problem)
            Dialogs.Warning(asker, files.Count > 1 ? "Файловете не са отворени" : "Файлът не е отворен", problem);
    }

    /// <summary>Opens files of a format in its window; what went wrong, or null.</summary>
    private string? OpenFormat(IClientFormat format, List<FormatFile> files, Form asker)
    {
        files = [.. files.DistinctBy(f => Path.GetFullPath(f.Path), StringComparer.OrdinalIgnoreCase)];

        // New files beside the open ones: together, or instead of them.
        if (_formatWindows.GetValueOrDefault(format.Id) is { Batch: { } open } window)
        {
            var known = open.Sources.Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (files.All(f => !known.Contains(Path.GetFullPath(f.Path))))
            {
                bool one = open.Sources.Count == 1;
                int answer = Dialogs.Choose(asker, $"В „{window.Title}“ {(one ? "е отворен" : "са отворени")} {open.SourceNames}",
                    "Новите файлове могат да се добавят към тях: всички се прочитат наново и стават един файл за Делта Pro.",
                    "Добави към отворените", "Отвори само новите", "Отказ");
                if (answer is not (0 or 1)) return null;
                if (answer == 0)
                {
                    try
                    {
                        files = [.. open.Sources.Select(p => new FormatFile(p, WorkbookLoader.Load(p))), .. files];
                    }
                    catch (ConvertException ex)
                    {
                        return ex.Message;
                    }
                }
            }
        }

        OperationBatch batch;
        Cursor.Current = Cursors.WaitCursor;
        try
        {
            batch = FormatReader.Read(format, [.. files.Select(f => (f.Path, f.Sheets))], App.FormatSettingsOf(format));
        }
        catch (ConvertException ex)
        {
            return ex.Message;
        }
        finally
        {
            Cursor.Current = Cursors.Default;
        }

        var target = FormatWindowOf(format);
        if (!target.LeaveWork()) return null;

        foreach (var file in Enumerable.Reverse(files)) App.Settings.AddRecent(file.Path);
        App.Save();
        RefreshRecent();

        target.Show(batch);
        ShowFormat(format);
        return null;
    }

    public void ShowFormatSettings(Form asker, IClientFormat format)
    {
        using var form = new FormatSettingsForm(App, format);
        if (form.ShowDialog(asker) != DialogResult.OK) return;

        foreach (var card in _formatCards) card.Rename(TitleOf);
        if (_formatWindows.GetValueOrDefault(format.Id) is { } window)
        {
            window.RefreshTitle();
            if (window.Batch is { } batch) ReadAgain(window, format, batch.Sources, asker);
        }

        App.RaiseSettingsChanged();
        ModuleChanged();
    }

    // The accounts, the texts and the deal type of a format are taken when its files are read.
    private void ReadAgain(ModuleForm window, IClientFormat format, IReadOnlyList<string> paths, Form asker)
    {
        if (window.HasUnsavedEdits &&
            !Dialogs.Ask(asker, "Да прочета ли файловете наново?",
                "Сметките, основанието и видът сделка се вземат при прочитане на файловете. Ако ги прочета наново, " +
                "корекциите в отворените ще се загубят; иначе новите настройки ще важат при следващото им отваряне.",
                "Прочети наново", "Запази корекциите", warning: true))
            return;

        Cursor.Current = Cursors.WaitCursor;
        try
        {
            window.Show(FormatReader.Read(format, paths, App.FormatSettingsOf(format)));
        }
        catch (ConvertException ex)
        {
            Dialogs.Warning(asker, "Файловете не можаха да бъдат прочетени наново", ex.Message);
        }
        finally
        {
            Cursor.Current = Cursors.Default;
        }
    }

    // ----- settings, deal types, updates -----

    public void ShowSettings(Form asker, OperationBatch? batch)
    {
        using var form = new SettingsForm(App, batch);
        if (form.ShowDialog(asker) == DialogResult.OK) App.RaiseSettingsChanged();
    }

    // The exceptions of a client are there when it is clear which client.
    private OperationBatch? OnlyClient()
    {
        var open = _windows.Values.Select(w => w.Batch).OfType<OperationBatch>().ToList();
        return open.Select(b => b.ClientEik).Distinct().Count() == 1 ? open[0] : null;
    }

    private void ShowDealTypes(Form asker)
    {
        using var form = new DealTypesForm();
        form.ShowDialog(asker);
    }

    private void ShowRates()
    {
        using var form = new RatesForm(App);
        form.ShowDialog(this);
    }

    private void ShowClients()
    {
        using var form = new ClientsForm(App, _windows.Values.Select(w => w.Batch).OfType<OperationBatch>().ToList());
        form.ShowDialog(this);
        if (form.AnythingChanged) App.RaiseSettingsChanged();
    }

    private void ShowUpdates()
    {
        if (AllWindows.Any(w => w.HasUnsavedEdits) &&
            !Dialogs.Ask(this, "Има незаписани корекции", "При обновяване програмата се рестартира и корекциите ще се загубят.",
                "Продължи", "Отказ", warning: true))
            return;

        using var form = new UpdateForm(App, _updates);
        if (form.ShowDialog(this) == DialogResult.OK) RestartAfterUpdate();
    }

    private void RestartAfterUpdate()
    {
        _news.Visible = false;
        Program.RestartRequested = true;
        Application.Exit();
    }

    // The first start of another version says so, and what is new in it.
    private void TellUpdated()
    {
        if (_replaced is not { } old || old == AppInfo.Version) return;

        var close = new FlatButton("Добре", ButtonLook.Quiet);
        close.Click += (_, _) => _updated.Visible = false;
        if (old > AppInfo.Version)
        {
            _updated.Show($"Върната е версия {AppInfo.VersionText}.", close);
            return;
        }

        string notes = Changelog.Between(old, AppInfo.Version);
        var whatsNew = new FlatButton("Какво е ново…", ButtonLook.Primary);
        whatsNew.Use(Palette.Purchases);
        whatsNew.Click += (_, _) =>
        {
            using var form = new WhatsNewForm($"Ново от версия {old.ToString(3)} досега", notes);
            form.ShowDialog(this);
        };
        _updated.Show($"Програмата е обновена от {old.ToString(3)} на {AppInfo.VersionText}.", whatsNew, close);
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        TellUpdated();

        if (App.LoadProblem.Length > 0)
            Dialogs.Warning(this, "Настройките не можаха да бъдат прочетени",
                "Програмата започва със стандартните. Повреденият файл е запазен с разширение .bad.\n\n" + App.LoadProblem);

        TellDatabaseProblem();
        _ = App.Rates.UpdateQuietlyAsync();

        if (!App.Settings.CheckForUpdates) return;
        try
        {
            var release = await _updates.FindNewerAsync();
            if (release == null || IsDisposed) return;

            var install = new FlatButton("Обнови…", ButtonLook.Primary);
            install.Click += (_, _) => ShowUpdates();
            var later = new FlatButton("По-късно", ButtonLook.Quiet);
            later.Click += (_, _) => _news.Visible = false;
            _news.Show($"Има нова версия {release.Version.ToString(3)}.", install, later);
        }
        catch (Exception ex) when (ex is UpdateException or OperationCanceledException)
        {
            // No internet, no news. The window „Обновяване" says why when asked.
        }
    }

    // Without a database there are no exchange rates and the clients are not kept.
    private void TellDatabaseProblem()
    {
        if (App.DatabaseProblem.Length == 0) return;
        var close = new FlatButton("Добре", ButtonLook.Quiet);
        close.Click += (_, _) => _database.Visible = false;
        _database.Show(App.DatabaseProblem.Replace('\n', ' '), close);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) App.Rates.Changed -= RefreshRates;
        base.Dispose(disposing);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyData != (Keys.Control | Keys.O)) return;
        e.Handled = true;
        if (_tabs.SelectedIndex == 1)
        {
            var paths = ExcelFiles.PickMany(this, "Файлове – Други формати");
            if (paths.Count > 0) OpenFiles(paths, null, this);
        }
        else if (ExcelFiles.Pick(this) is { } path)
        {
            OpenFiles([path], null, this);
        }
    }
}
