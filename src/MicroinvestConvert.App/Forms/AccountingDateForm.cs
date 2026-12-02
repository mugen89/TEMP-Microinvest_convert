using MicroinvestConvert.App.Ui;
using MicroinvestConvert.Core.Model;

namespace MicroinvestConvert.App.Forms;

/// <summary>
/// „Сч. дата…“: the accounting date (column C, and P with it) of many documents at once – a date
/// of one's choice but never before the document, the date of each document, or the rule again.
/// What it will do is said before it is done.
/// </summary>
internal sealed class AccountingDateForm : AppForm
{
    private readonly IReadOnlyList<OperationDocument> _selected, _shown;
    private readonly RadioButton _onSelected = Radio("");
    private readonly RadioButton _onShown = Radio("");
    private readonly RadioButton _chosen = Radio("Дата:");
    private readonly RadioButton _ownDate = Radio("Датата на всеки документ");
    private readonly RadioButton _rule = Radio("Автоматично – по правилото");
    private readonly DateTimePicker _date = new()
    {
        Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy", Width = 120, Margin = new Padding(3, 3, 3, 3),
    };
    private readonly Label _outcome = Make.Text("", Theme.Ink, 490);
    private readonly FlatButton _apply = new("Задай", ButtonLook.Primary);

    /// <summary>What is to be set: the document and its accounting date as text (empty = by the rule).</summary>
    public IReadOnlyList<(OperationDocument Document, string Date)> Changes { get; private set; } = [];

    /// <param name="selected">The chosen documents.</param>
    /// <param name="shown">The documents the table shows.</param>
    /// <param name="rule">What the rule gives, in words.</param>
    public AccountingDateForm(IReadOnlyList<OperationDocument> selected, IReadOnlyList<OperationDocument> shown, string rule)
    {
        _selected = selected;
        _shown = shown;

        Text = "Счетоводна дата";
        AsDialog(560, 420, 520, 400, maximize: false);

        _onSelected.Text = $"Избраните документи ({selected.Count})";
        _onShown.Text = $"Всички показани ({shown.Count})";
        _onSelected.Enabled = selected.Count > 0;
        (selected.Count > 1 ? _onSelected : _onShown).Checked = true;
        _chosen.Checked = true;
        _date.Value = LatestDate(Scope()) ?? DateTime.Today;

        foreach (var radio in new[] { _onSelected, _onShown, _chosen, _ownDate, _rule })
            radio.CheckedChanged += (_, _) => Explain();
        _onSelected.CheckedChanged += (_, _) => { if (_onSelected.Checked) _date.Value = LatestDate(Scope()) ?? _date.Value; };
        _onShown.CheckedChanged += (_, _) => { if (_onShown.Checked) _date.Value = LatestDate(Scope()) ?? _date.Value; };
        _date.ValueChanged += (_, _) =>
        {
            _chosen.Checked = true;
            Explain();
        };

        var scope = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Margin = new Padding(0, 0, 0, 8) };
        scope.Controls.Add(Make.Label("За кои", font: Theme.Bold));
        scope.Controls.Add(_onSelected);
        scope.Controls.Add(_onShown);

        var how = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 0, 0, 8) };
        how.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        how.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var what = Make.Label("Каква", font: Theme.Bold);
        how.Controls.Add(what, 0, 0);
        how.SetColumnSpan(what, 2);
        how.Controls.Add(_chosen, 0, 1);
        how.Controls.Add(_date, 1, 1);
        how.Controls.Add(_ownDate, 0, 2);
        how.SetColumnSpan(_ownDate, 2);
        how.Controls.Add(_rule, 0, 3);
        how.SetColumnSpan(_rule, 2);
        var ruleText = Make.Text("Правилото: " + rule + ".", Theme.Muted, 500);
        ruleText.Margin = new Padding(22, 0, 3, 6);
        how.Controls.Add(ruleText, 0, 4);
        how.SetColumnSpan(ruleText, 2);

        // Radio buttons are a group with those in the same panel: the two questions are apart.
        var radios = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = Padding.Empty };
        radios.Controls.Add(scope);
        radios.Controls.Add(how);

        _apply.Click += (_, _) => Accept();
        var cancel = new FlatButton("Отказ", ButtonLook.Quiet);
        cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        AcceptButton = _apply;
        CancelButton = cancel;
        var buttons = Make.Flow(cancel, _apply);
        buttons.Anchor = AnchorStyles.Right;
        buttons.Margin = new Padding(8);

        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(14, 10, 14, 4), BackColor = Theme.Surface };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        body.Controls.Add(radios, 0, 0);
        _outcome.Margin = new Padding(3, 4, 3, 3);
        body.Controls.Add(_outcome, 0, 1);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(body, 0, 0);
        root.Controls.Add(buttons, 0, 1);
        Controls.Add(root);

        Explain();
        EndLayout();
    }

    private static RadioButton Radio(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(3, 4, 3, 2), UseMnemonic = false };

    private IReadOnlyList<OperationDocument> Scope() => _onSelected.Checked ? _selected : _shown;

    private static DateTime? LatestDate(IEnumerable<OperationDocument> documents) =>
        documents.Select(d => d.Date).OfType<DateTime>().DefaultIfEmpty().Max() is var latest && latest != default ? latest : null;

    /// <summary>The accounting date each document of the scope would get; empty text = by the rule.</summary>
    private List<(OperationDocument Document, string Date)> Planned()
    {
        DateTime chosen = _date.Value.Date;
        return Scope().Select(d => (d, _rule.Checked ? ""
            : _ownDate.Checked ? Fmt.Date(d.Date)
            : Fmt.Date(d.Date is { } own && own > chosen ? own : chosen))).ToList();
    }

    // What will happen, before it does.
    private void Explain()
    {
        var scope = Scope();
        int count = scope.Count;
        _apply.Enabled = count > 0;
        if (count == 0)
        {
            _outcome.Text = "Няма документи.";
            return;
        }

        if (_rule.Checked)
        {
            int byHand = scope.Count(d => d.AccountingDateOverride != null);
            _outcome.Text = byHand == 0
                ? "✔ Датите вече са по правилото."
                : $"Ръчно зададената дата отпада в {Fmt.Documents(byHand)}; датата им се изчислява по правилото.";
            return;
        }

        int noDate = scope.Count(d => d.Date == null);
        if (_ownDate.Checked)
        {
            _outcome.Text = $"✔ {(count == 1 ? "Документът получава" : "Всеки документ получава")} своята дата." +
                            (noDate > 0 ? $"\n⚠ Без дата на документа: {noDate} – при тях важи правилото." : "");
            return;
        }

        DateTime chosen = _date.Value.Date;
        int later = scope.Count(d => d.Date > chosen);
        string day = Fmt.Date(chosen);
        _outcome.Text = later == 0
            ? $"✔ {(count == 1 ? "Документът получава" : $"Всички {count} документа получават")} {day}." +
              (noDate > 0 ? $" Без дата на документа: {noDate}." : "")
            : $"⚠ Счетоводната дата не може да предхожда документа.\n" +
              $"с {day}: {count - later - noDate}  ·  с датата на документа (по-късна): {later}" +
              (noDate > 0 ? $"  ·  без дата на документа: {noDate} (с {day})" : "");
    }

    // Only what changes: a document that has the date already keeps it as it is.
    private void Accept()
    {
        Changes = Planned().Where(p => p.Date.Length == 0
            ? p.Document.AccountingDateOverride != null
            : p.Date != Fmt.Date(p.Document.AccountingDate)).ToList();
        DialogResult = DialogResult.OK;
    }
}
