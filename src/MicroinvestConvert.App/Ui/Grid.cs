using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;

namespace MicroinvestConvert.App.Ui;

/// <summary>
/// The table used everywhere: reads its cells through delegates (virtual mode), sorts by a
/// click on a header and is edited like Excel – a pasted block (tiled over a larger selection),
/// Delete, Ctrl+X, Ctrl+D and Ctrl+R; Ctrl+Z asks the owner to undo. With <see cref="Filterable"/>
/// every header has a funnel at its right end that filters by the values of its column.
/// </summary>
internal sealed class Grid<T> : DataGridView where T : class
{
    internal sealed class Column
    {
        public required string Header { get; init; }
        public required Func<T, object?> Get { get; init; }
        public int Width { get; init; } = 90;
        public bool Fill { get; init; }
        public bool Right { get; init; }
        public bool Center { get; init; }
        public string Tip { get; init; } = "";

        /// <summary>Sets the value from text; returns an error or null. Null delegate = read-only.</summary>
        public Func<T, string, string?>? Set { get; init; }

        /// <summary>The text <see cref="Set"/> takes back, when the shown value is not it (Ctrl+D, Ctrl+R).</summary>
        public Func<T, string>? Raw { get; init; }

        /// <summary>The values of a drop-down; <see cref="ItemLabel"/> is what its list shows.</summary>
        public IReadOnlyList<string>? Items { get; init; }
        public Func<string, string>? ItemLabel { get; init; }
        public bool IsCheck { get; init; }

        /// <summary>What to sort by, when it is not the shown value.</summary>
        public Func<T, IComparable?>? SortKey { get; init; }
    }

    /// <summary>How an empty cell is listed in a filter.</summary>
    internal const string Blank = "(празни)";

    private const string AllValues = "(Избери всички)";
    private const int FunnelSpace = 16;   // at 96 DPI

    private readonly List<Column> _columns = [];
    private List<T> _given = [];
    private List<T> _rows = [];
    private readonly Dictionary<int, HashSet<string>> _filters = [];
    private int _sortColumn = -1;
    private bool _sortDescending;
    private bool _filterable;

    /// <summary>After one or more cells of these rows were changed by the user.</summary>
    public event Action<IReadOnlyList<T>>? Edited;

    /// <summary>Just before the user changes cells of these rows: the moment to remember them.</summary>
    public event Action<IReadOnlyList<T>>? BeforeEdit;

    /// <summary>Ctrl+Z outside a cell being typed in.</summary>
    public event Action? UndoRequested;

    /// <summary>A filter was set or cleared.</summary>
    public event Action? FiltersChanged;

    /// <summary>A double click on a cell that is not edited.</summary>
    public event Action<T>? RowActivated;

    /// <summary>The colours of a row or cell; called for every painted cell.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Action<T, int, DataGridViewCellStyle>? StyleCell { get; set; }

    public Grid()
    {
        DoubleBuffered = true;
        VirtualMode = true;
        AutoGenerateColumns = false;
        AllowUserToAddRows = false;
        AllowUserToDeleteRows = false;
        AllowUserToResizeRows = false;
        RowHeadersVisible = false;
        Dock = DockStyle.Fill;
        BorderStyle = BorderStyle.None;
        BackgroundColor = Theme.Surface;
        GridColor = Color.FromArgb(230, 235, 240);
        CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
        ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        EnableHeadersVisualStyles = false;
        ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        SelectionMode = DataGridViewSelectionMode.CellSelect;
        EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
        ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText;
        ShowCellToolTips = true;

        DefaultCellStyle.Font = Theme.Base;
        DefaultCellStyle.ForeColor = Theme.Ink;
        DefaultCellStyle.SelectionForeColor = Theme.Ink;
        DefaultCellStyle.Padding = new Padding(3, 0, 3, 0);
        AlternatingRowsDefaultCellStyle.BackColor = Theme.AltRow;
        ColumnHeadersDefaultCellStyle.Font = Theme.Bold;
        ColumnHeadersDefaultCellStyle.ForeColor = Theme.Ink;
        ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
        ColumnHeadersDefaultCellStyle.Padding = new Padding(3, 0, 3, 0);
        Use(Palette.Neutral);
    }

    public void Use(Palette palette)
    {
        ColumnHeadersDefaultCellStyle.BackColor = palette.Header;
        ColumnHeadersDefaultCellStyle.SelectionBackColor = palette.Header;
        ColumnHeadersDefaultCellStyle.SelectionForeColor = Theme.Ink;
        DefaultCellStyle.SelectionBackColor = palette.SoftBorder;
    }

    /// <summary>Heights in pixels at 96 DPI.</summary>
    public void SetHeights(int row, int header)
    {
        RowTemplate.Height = row;
        ColumnHeadersHeight = header;
    }

    // DataGridView leaves its columns and rows out of the scaling of the window.
    protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
    {
        base.ScaleControl(factor, specified);
        if (factor.Width == 1f && factor.Height == 1f) return;

        foreach (DataGridViewColumn column in Columns)
        {
            column.MinimumWidth = Math.Max(2, (int)Math.Round(column.MinimumWidth * factor.Width));
            if (column.AutoSizeMode != DataGridViewAutoSizeColumnMode.Fill)
                column.Width = (int)Math.Round(column.Width * factor.Width);
        }

        SetHeights((int)Math.Round(RowTemplate.Height * factor.Height), (int)Math.Round(ColumnHeadersHeight * factor.Height));
        _funnel = (int)Math.Round(_funnel * factor.Width);
        MakeRoomForFunnels();
        if (RowCount > 0) Rebuild();   // rows take their height when they are added
    }

    // ----- columns and rows -----

    public int AddColumn(Column column)
    {
        DataGridViewColumn view;
        if (column.IsCheck)
        {
            view = new DataGridViewCheckBoxColumn();
        }
        else if (column.Items != null)
        {
            var combo = new DataGridViewComboBoxColumn
            {
                FlatStyle = FlatStyle.Flat,
                DisplayStyle = DataGridViewComboBoxDisplayStyle.DropDownButton,
                DisplayStyleForCurrentCellOnly = true,
                DropDownWidth = 360,
            };
            combo.Items.AddRange([.. column.Items]);
            view = combo;
        }
        else
        {
            view = new DataGridViewTextBoxColumn();
        }

        // The funnel of a filter takes the room of its own, not that of the title.
        int funnel = _filterable && column.Header.Length > 0 ? _funnel + 2 : 0;
        view.HeaderText = column.Header;
        view.Width = column.Width + funnel;
        view.MinimumWidth = 24;
        view.ReadOnly = column.Set == null;
        view.SortMode = DataGridViewColumnSortMode.Programmatic;
        view.ToolTipText = column.Tip.Length > 0 ? column.Tip : column.Header;
        if (column.Fill)
        {
            view.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            view.MinimumWidth = column.Width + funnel;
        }

        if (column.Right) view.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        if (column.Center) view.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        if (column.Right) view.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;

        _columns.Add(column);
        Columns.Add(view);
        MakeRoomForFunnels();
        return _columns.Count - 1;
    }

    /// <summary>The rows shown: those given, less the ones a filter hides, in the chosen order.</summary>
    public IReadOnlyList<T> Items => _rows;

    public void SetRows(IEnumerable<T> rows)
    {
        _given = rows.ToList();
        Rebuild();
    }

    private void Rebuild()
    {
        if (IsCurrentCellInEditMode) EndEdit();   // another window may ask for the refresh

        var current = Current;
        int row = CurrentCell?.RowIndex ?? 0, column = CurrentCell?.ColumnIndex ?? -1;
        _rows = _filters.Count == 0 ? [.. _given] : [.. _given.Where(r => Passes(r, except: -1))];
        if (_sortColumn >= 0) SortRows();

        RowCount = 0;            // drops stale cell state
        RowCount = _rows.Count;
        int at = current != null ? _rows.IndexOf(current) : -1;
        if (at < 0 && _rows.Count > 0) at = Math.Clamp(row, 0, _rows.Count - 1);   // the one after it
        if (at >= 0) CurrentCell = this[column >= 0 && Columns[column].Visible ? column : FirstVisibleColumn(), at];
        Invalidate();
    }

    /// <summary>Goes to a row; false when it is not shown.</summary>
    public bool GoTo(T row)
    {
        int at = _rows.IndexOf(row);
        if (at < 0) return false;
        ClearSelection();
        CurrentCell = this[CurrentCell?.ColumnIndex ?? FirstVisibleColumn(), at];
        CurrentCell.Selected = true;
        return true;
    }

    protected override void OnCellDoubleClick(DataGridViewCellEventArgs e)
    {
        base.OnCellDoubleClick(e);
        if (e.RowIndex >= 0 && e.RowIndex < _rows.Count && e.ColumnIndex >= 0 && (ReadOnly || Columns[e.ColumnIndex].ReadOnly))
            RowActivated?.Invoke(_rows[e.RowIndex]);
    }

    private int FirstVisibleColumn() => Columns.GetFirstColumn(DataGridViewElementStates.Visible)?.Index ?? 0;

    private List<int> VisibleColumns() => Columns.Cast<DataGridViewColumn>().Where(c => c.Visible)
        .OrderBy(c => c.DisplayIndex).Select(c => c.Index).ToList();

    public T? Current => CurrentCell is { } cell && cell.RowIndex < _rows.Count ? _rows[cell.RowIndex] : null;

    /// <summary>The rows with at least one selected cell, in their order.</summary>
    public List<T> SelectedItems() => SelectedCells.Cast<DataGridViewCell>()
        .Select(c => c.RowIndex).Where(i => i >= 0 && i < _rows.Count).Distinct().OrderBy(i => i)
        .Select(i => _rows[i]).ToList();

    // ----- values -----

    protected override void OnCellValueNeeded(DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex >= 0 && e.RowIndex < _rows.Count && e.ColumnIndex < _columns.Count)
            e.Value = _columns[e.ColumnIndex].Get(_rows[e.RowIndex]);
        base.OnCellValueNeeded(e);
    }

    protected override void OnCellValuePushed(DataGridViewCellValueEventArgs e)
    {
        base.OnCellValuePushed(e);
        if (e.RowIndex < 0 || e.RowIndex >= _rows.Count) return;

        var row = _rows[e.RowIndex];
        string text = e.Value switch { bool b => b ? "1" : "", _ => e.Value?.ToString() ?? "" };
        BeforeEdit?.Invoke([row]);
        string? error = _columns[e.ColumnIndex].Set?.Invoke(row, text);

        // The edit is still being committed; what follows may rebuild rows.
        BeginInvoke(() =>
        {
            if (error != null) Dialogs.Warning(FindForm(), "Стойността не е приета", error);
            else Edited?.Invoke([row]);
            Invalidate();
        });
    }

    // What Set takes back: a tick is „1" or nothing.
    private string EditText(T row, int column) => _columns[column].Raw?.Invoke(row) ?? _columns[column].Get(row) switch
    {
        bool b => b ? "1" : "",
        var value => value?.ToString() ?? "",
    };

    protected override void OnCellFormatting(DataGridViewCellFormattingEventArgs e)
    {
        base.OnCellFormatting(e);
        if (e.RowIndex >= 0 && e.RowIndex < _rows.Count && e.CellStyle != null)
            StyleCell?.Invoke(_rows[e.RowIndex], e.ColumnIndex, e.CellStyle);
    }

    // A value outside the list of a drop-down is shown as it is, without complaint.
    protected override void OnDataError(bool displayErrorDialogIfNoHandler, DataGridViewDataErrorEventArgs e) => e.ThrowException = false;

    // ----- editing -----

    protected override void OnCurrentCellDirtyStateChanged(EventArgs e)
    {
        base.OnCurrentCellDirtyStateChanged(e);
        // A tick and a choice from a list take effect at once.
        if (IsCurrentCellDirty && CurrentCell is DataGridViewCheckBoxCell or DataGridViewComboBoxCell)
            CommitEdit(DataGridViewDataErrorContexts.Commit);
    }

    protected override void OnEditingControlShowing(DataGridViewEditingControlShowingEventArgs e)
    {
        base.OnEditingControlShowing(e);
        if (e.Control is not ComboBox combo || CurrentCell == null) return;

        var label = _columns[CurrentCell.ColumnIndex].ItemLabel;
        combo.DrawItem -= DrawComboItem;
        combo.DrawMode = label != null ? DrawMode.OwnerDrawFixed : DrawMode.Normal;
        if (label != null) combo.DrawItem += DrawComboItem;
    }

    private void DrawComboItem(object? sender, DrawItemEventArgs e)
    {
        if (sender is not ComboBox combo || e.Index < 0 || CurrentCell == null) return;
        string value = combo.Items[e.Index]?.ToString() ?? "";

        // The closed box shows the short value, the list shows the whole label.
        bool closed = (e.State & DrawItemState.ComboBoxEdit) != 0;
        string text = closed ? value : _columns[CurrentCell.ColumnIndex].ItemLabel?.Invoke(value) ?? value;

        e.DrawBackground();
        TextRenderer.DrawText(e.Graphics, text, e.Font, e.Bounds, e.ForeColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        e.DrawFocusRectangle();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (!IsCurrentCellInEditMode)
        {
            switch (keyData)
            {
                case Keys.Control | Keys.V:
                    Paste();
                    return true;
                case Keys.Delete:
                    Apply(EditableSelection().Select(c => (c.Row, c.Column, "")));
                    return true;
                case Keys.Control | Keys.X:
                    Cut();
                    return true;
                case Keys.Control | Keys.D:
                    Fill(down: true);
                    return true;
                case Keys.Control | Keys.R:
                    Fill(down: false);
                    return true;
                case Keys.Control | Keys.Z:
                    UndoRequested?.Invoke();
                    return true;
                case Keys.Control | Keys.Shift | Keys.L when _filterable:
                    ClearFilters();
                    return true;
            }
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private bool IsEditable(int column) =>
        !ReadOnly && !Columns[column].ReadOnly && _columns[column] is { Set: not null, IsCheck: false };

    private IEnumerable<(int Row, int Column)> EditableSelection() => SelectedCells.Cast<DataGridViewCell>()
        .Where(c => c.Visible && c.RowIndex < _rows.Count && IsEditable(c.ColumnIndex))
        .OrderBy(c => c.RowIndex).ThenBy(c => c.ColumnIndex)
        .Select(c => (c.RowIndex, c.ColumnIndex));

    private void Paste()
    {
        try { PasteText(Clipboard.GetText()); }
        catch (ExternalException) { }   // the clipboard is busy
    }

    private void Cut()
    {
        if (GetClipboardContent() is not { } content) return;
        try { Clipboard.SetDataObject(content); }
        catch (ExternalException) { return; }   // nothing copied, nothing cleared
        Apply(EditableSelection().Select(c => (c.Row, c.Column, "")));
    }

    /// <summary>
    /// One value fills every selected cell. A block goes down and right from the first selected
    /// cell – or, over a selection that is a whole multiple of it, fills it again and again.
    /// </summary>
    internal void PasteText(string text)
    {
        if (text.Length == 0 || SelectedCells.Count == 0) return;

        var block = text.TrimEnd('\r', '\n').Split('\n').Select(l => l.TrimEnd('\r').Split('\t')).ToList();
        if (block.Count == 1 && block[0].Length == 1)
        {
            Apply(EditableSelection().Select(c => (c.Row, c.Column, block[0][0])));
            return;
        }

        var selected = SelectedCells.Cast<DataGridViewCell>().Where(c => c.Visible).ToList();
        if (selected.Count == 0) return;
        var visible = VisibleColumns();
        int top = selected.Min(c => c.RowIndex), bottom = selected.Max(c => c.RowIndex);
        int left = selected.Min(c => visible.IndexOf(c.ColumnIndex)), right = selected.Max(c => visible.IndexOf(c.ColumnIndex));
        int height = bottom - top + 1, width = right - left + 1, blockWidth = block.Max(r => r.Length);

        bool tile = selected.Count == height * width && (height > block.Count || width > blockWidth) &&
                    height % block.Count == 0 && width % blockWidth == 0;
        int rows = tile ? height : block.Count, columns = tile ? width : blockWidth;

        var cells = new List<(int, int, string)>();
        for (int r = 0; r < rows && top + r < _rows.Count; r++)
        {
            var line = block[r % block.Count];
            for (int c = 0; c < columns && left + c < visible.Count; c++)
            {
                int column = visible[left + c];
                if (c % blockWidth < line.Length && IsEditable(column)) cells.Add((top + r, column, line[c % blockWidth]));
            }
        }

        Apply(cells);
    }

    /// <summary>
    /// Ctrl+D: the first selected cell of every column goes into the ones below it; Ctrl+R: the
    /// first of every row into the ones right of it. One selected cell takes the one above or left.
    /// </summary>
    internal void Fill(bool down)
    {
        var selected = SelectedCells.Cast<DataGridViewCell>().Where(c => c.Visible && c.RowIndex < _rows.Count).ToList();
        var visible = VisibleColumns();
        var cells = new List<(int, int, string)>();

        if (down)
        {
            foreach (var column in selected.GroupBy(c => c.ColumnIndex).Where(g => IsEditable(g.Key)))
            {
                var rows = column.Select(c => c.RowIndex).Order().ToList();
                int source = rows.Count == 1 ? rows[0] - 1 : rows[0];
                if (source < 0) continue;
                string text = EditText(_rows[source], column.Key);
                cells.AddRange(rows.Where(r => r != source).Select(r => (r, column.Key, text)));
            }
        }
        else
        {
            foreach (var row in selected.GroupBy(c => c.RowIndex))
            {
                var columns = row.Select(c => c.ColumnIndex).OrderBy(visible.IndexOf).ToList();
                int at = visible.IndexOf(columns[0]);
                int source = columns.Count == 1 ? (at > 0 ? visible[at - 1] : -1) : columns[0];
                if (source < 0) continue;
                string text = EditText(_rows[row.Key], source);
                cells.AddRange(columns.Where(c => c != source && IsEditable(c)).Select(c => (row.Key, c, text)));
            }
        }

        Apply(cells);
    }

    private void Apply(IEnumerable<(int Row, int Column, string Text)> cells)
    {
        var list = cells.ToList();
        if (list.Count == 0) return;
        BeforeEdit?.Invoke(list.Select(c => _rows[c.Row]).Distinct().ToList());

        var changed = new List<T>();
        var errors = new List<string>();
        foreach (var (r, c, text) in list)
        {
            string? error = _columns[c].Set!(_rows[r], text);
            if (error == null) changed.Add(_rows[r]);
            else if (!errors.Contains(error)) errors.Add(error);
        }

        if (changed.Count > 0) Edited?.Invoke(changed.Distinct().ToList());
        Invalidate();
        if (errors.Count > 0) Dialogs.Warning(FindForm(), "Част от стойностите не са приети", string.Join("\n", errors.Take(8)));
    }

    // ----- sorting -----

    protected override void OnColumnHeaderMouseClick(DataGridViewCellMouseEventArgs e)
    {
        // The funnel at the right end of the header filters; the rest of it sorts.
        if (e.Button == MouseButtons.Left && IsFilterable(e.ColumnIndex) && e.X >= Columns[e.ColumnIndex].Width - _funnel - 2)
        {
            ShowFilter(e.ColumnIndex);
            return;
        }

        base.OnColumnHeaderMouseClick(e);
        if (e.Button != MouseButtons.Left || e.ColumnIndex < 0) return;

        if (_sortColumn == e.ColumnIndex && _sortDescending) _sortColumn = -1;   // third click: the order of the file
        else
        {
            _sortDescending = _sortColumn == e.ColumnIndex;
            _sortColumn = e.ColumnIndex;
        }

        foreach (DataGridViewColumn column in Columns) column.HeaderCell.SortGlyphDirection = SortOrder.None;
        if (_sortColumn >= 0)
            Columns[_sortColumn].HeaderCell.SortGlyphDirection = _sortDescending ? SortOrder.Descending : SortOrder.Ascending;
        SortRequested?.Invoke();
    }

    /// <summary>The owner gives the rows again (in the order of the file); they are then sorted.</summary>
    public event Action? SortRequested;

    private void SortRows()
    {
        var column = _columns[_sortColumn];
        object? Key(T row) => column.SortKey != null ? column.SortKey(row) : column.Get(row)?.ToString();
        var sorted = _sortDescending
            ? _rows.OrderByDescending(Key, KeyComparer.Instance)
            : _rows.OrderBy(Key, KeyComparer.Instance);
        _rows = sorted.ToList();
    }

    private sealed class KeyComparer : IComparer<object?>
    {
        public static readonly KeyComparer Instance = new();

        public int Compare(object? x, object? y) => (x, y) switch
        {
            (null, null) => 0,
            (null, _) => -1,
            (_, null) => 1,
            (string a, string b) => string.Compare(a, b, Fmt.Bulgarian, CompareOptions.IgnoreCase),
            (IComparable a, _) => a.CompareTo(y),
            _ => 0,
        };
    }

    // ----- filters -----

    private int _funnel = FunnelSpace;

    /// <summary>Every header with a title gets a funnel at its right end, and its column the room for it.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Filterable
    {
        get => _filterable;
        set
        {
            if (_filterable == value) return;
            _filterable = value;
            int room = (_funnel + 2) * (value ? 1 : -1);
            foreach (DataGridViewColumn column in Columns)
            {
                if (_columns[column.Index].Header.Length == 0) continue;
                if (column.AutoSizeMode == DataGridViewAutoSizeColumnMode.Fill) column.MinimumWidth = Math.Max(24, column.MinimumWidth + room);
                else column.Width = Math.Max(column.MinimumWidth, column.Width + room);
            }

            MakeRoomForFunnels();
        }
    }

    public bool HasFilters => _filters.Count > 0;

    /// <summary>The headers of the columns that are filtered now.</summary>
    public IEnumerable<string> FilteredColumns => _filters.Keys.Order().Select(c => _columns[c].Header);

    private bool IsFilterable(int column) => _filterable && column >= 0 && column < _columns.Count && _columns[column].Header.Length > 0;

    // The title and the sort mark keep out of the way of the funnel.
    private void MakeRoomForFunnels()
    {
        for (int i = 0; i < Columns.Count; i++)
        {
            var style = Columns[i].HeaderCell.Style;
            var room = new Padding(3, 0, IsFilterable(i) ? _funnel + 2 : 3, 0);
            if (style.Padding != room) style.Padding = room;
        }
    }

    // What a filter lists for a cell.
    private string FilterText(T row, int column)
    {
        string text = _columns[column].Get(row) switch
        {
            bool b => b ? "да" : "не",
            var value => value?.ToString() ?? "",
        };
        return text.Length == 0 ? Blank : text;
    }

    private bool Passes(T row, int except)
    {
        foreach (var (column, allowed) in _filters)
            if (column != except && !allowed.Contains(FilterText(row, column))) return false;
        return true;
    }

    /// <summary>What a column can be filtered by: the values of the rows that the other filters let through.</summary>
    internal List<string> FilterValues(int column) => _given.Where(r => Passes(r, except: column))
        .Select(r => FilterText(r, column)).Distinct()
        .OrderBy(v => v == Blank ? 0 : 1).ThenBy(v => v, ValueComparer.Instance).ToList();

    /// <summary>Only the rows whose value in the column is one of these; null = every row.</summary>
    internal void SetFilter(int column, IEnumerable<string>? allowed)
    {
        if (allowed == null) _filters.Remove(column);
        else _filters[column] = new HashSet<string>(allowed);
        Rebuild();
        FiltersChanged?.Invoke();
    }

    public void ClearFilters()
    {
        if (_filters.Count == 0) return;
        _filters.Clear();
        Rebuild();
        FiltersChanged?.Invoke();
    }

    protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
    {
        base.OnCellPainting(e);
        if (e.Handled || e.RowIndex != -1 || !IsFilterable(e.ColumnIndex) || e.Graphics is not { } graphics) return;

        e.Paint(e.ClipBounds, DataGridViewPaintParts.All);
        bool active = _filters.ContainsKey(e.ColumnIndex);
        int size = Math.Max(7, _funnel * 9 / 16), x = e.CellBounds.Right - _funnel + (_funnel - size) / 2 - 2;
        int y = e.CellBounds.Top + (e.CellBounds.Height - size) / 2, middle = x + size / 2;
        Point[] funnel =
        [
            new(x, y), new(x + size, y), new(middle + 1, y + size / 2), new(middle + 1, y + size),
            new(middle - 1, y + size - 1), new(middle - 1, y + size / 2),
        ];

        if (active)
        {
            using var brush = new SolidBrush(Theme.EditedInk);
            graphics.FillPolygon(brush, funnel);
        }
        else
        {
            using var pen = new Pen(Theme.Muted);
            graphics.DrawPolygon(pen, funnel);
        }

        e.Handled = true;
    }

    private void ShowFilter(int column)
    {
        if (IsCurrentCellInEditMode) EndEdit();
        var values = FilterValues(column);
        var allowed = _filters.GetValueOrDefault(column);

        var list = new CheckedListBox
        {
            CheckOnClick = true, IntegralHeight = false, BorderStyle = BorderStyle.None, Font = Theme.Base,
            Width = LogicalToDeviceUnits(Math.Clamp(Columns[column].Width * 96 / DeviceDpi + 60, 220, 380)),
            Height = LogicalToDeviceUnits(22 * Math.Clamp(values.Count + 1, 3, 14) + 4),
            Margin = new Padding(LogicalToDeviceUnits(4)),
        };
        list.Items.Add(AllValues, allowed == null);
        foreach (string value in values) list.Items.Add(value, allowed == null || allowed.Contains(value));

        var ok = new FlatButton("Филтрирай", ButtonLook.Primary);
        var clear = new FlatButton("Покажи всички", ButtonLook.Quiet);
        bool syncing = false;
        list.ItemCheck += (_, e) =>
        {
            if (syncing) return;
            syncing = true;
            if (e.Index == 0)
            {
                for (int i = 1; i < list.Items.Count; i++) list.SetItemChecked(i, e.NewValue == CheckState.Checked);
            }
            else
            {
                bool all = Enumerable.Range(1, list.Items.Count - 1)
                    .All(i => i == e.Index ? e.NewValue == CheckState.Checked : list.GetItemChecked(i));
                list.SetItemChecked(0, all);
            }

            syncing = false;
            BeginInvoke(() => ok.Enabled = list.CheckedIndices.Cast<int>().Any(i => i > 0));
        };

        var buttons = Make.Flow(clear, ok);
        buttons.Anchor = AnchorStyles.Right;
        var panel = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, RowCount = 2, BackColor = Theme.Surface, Margin = Padding.Empty };
        panel.Controls.Add(list, 0, 0);
        panel.Controls.Add(buttons, 0, 1);

        var host = new ToolStripControlHost(panel) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = true };
        var drop = new ToolStripDropDown { Padding = Padding.Empty, Font = Theme.Base };
        drop.Items.Add(host);
        drop.Closed += (_, _) => BeginInvoke(drop.Dispose);

        ok.Click += (_, _) =>
        {
            var chosen = list.CheckedItems.Cast<string>().Where(v => v != AllValues).ToList();
            drop.Close();
            SetFilter(column, chosen.Count == values.Count ? null : chosen);
        };
        clear.Click += (_, _) =>
        {
            drop.Close();
            SetFilter(column, null);
        };

        var header = GetCellDisplayRectangle(column, -1, false);
        drop.Show(this, new Point(Math.Max(0, header.Right - list.Width - LogicalToDeviceUnits(8)), header.Bottom));
        list.Focus();
    }

    // Numbers by their value, words as words.
    private sealed class ValueComparer : IComparer<string>
    {
        public static readonly ValueComparer Instance = new();

        public int Compare(string? x, string? y)
        {
            bool a = decimal.TryParse(x, NumberStyles.Number, Fmt.Bulgarian, out decimal m);
            bool b = decimal.TryParse(y, NumberStyles.Number, Fmt.Bulgarian, out decimal n);
            if (a && b) return m.CompareTo(n);
            if (a != b) return a ? -1 : 1;
            return string.Compare(x, y, Fmt.Bulgarian, CompareOptions.IgnoreCase);
        }
    }
}
