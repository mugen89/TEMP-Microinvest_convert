using MicroinvestConvert.App.Ui;
using MicroinvestConvert.Core.Exchange;
using MicroinvestConvert.Core.Model;
using MicroinvestConvert.Core.Rules;
using MicroinvestConvert.Core.Settings;
using MicroinvestConvert.Core.Values;

namespace MicroinvestConvert.App.Forms;

/// <summary>
/// „Сметки по валути": every account of the file that has amounts in a currency other than the euro,
/// once for each currency it has. The file has one account for a supplier whatever the currency, and
/// Делта Pro keeps a currency account in one: 431 in USD → 432. Edited like a sheet of Excel – typed,
/// pasted, Delete, Ctrl+D, Ctrl+Z – and kept for the firm or for every firm.
/// </summary>
internal sealed class CurrencyAccountsForm : AppForm
{
    public const string Caption = "Сметки по валути";
    private const int CurrencyColumn = 1, TargetColumn = 6;

    private sealed class Row
    {
        public required string Account { get; init; }
        public required string Analytic { get; init; }
        public required string Currency { get; init; }

        /// <summary>False for the cash account of the settings: it is never cut to three digits.</summary>
        public required bool FromFile { get; init; }

        public required string Name { get; init; }
        public required string Role { get; init; }
        public required int Documents { get; init; }

        /// <summary>The account in Делта Pro for the amounts in any currency – as on „Сметки".</summary>
        public required string Common { get; init; }

        public required string Original { get; init; }
        public string Target { get; set; } = "";

        public string Key => AccountText.Join(Account, Analytic);
        public bool IsEuro => Currency == Currencies.Euro;
        public bool Changed => Target != Original;
    }

    private readonly AppState _app;
    private readonly OperationBatch _batch;
    private readonly Palette _palette;
    private readonly Grid<Row> _grid = new() { Filterable = true };
    private readonly RadioButton _onlyClient, _everybody;
    private readonly FlatButton _save = new("Запомни", ButtonLook.Primary);
    private readonly Stack<string[]> _undo = new();
    private readonly List<Row> _rows;

    /// <summary>Are there accounts with amounts in a currency other than the euro – anything to show here?</summary>
    public static bool HasAny(OperationBatch batch) => batch.Documents.Any(d => d.InForeignCurrency);

    public CurrencyAccountsForm(AppState app, OperationBatch batch)
    {
        _app = app;
        _batch = batch;
        _palette = Palette.For(batch.Kind);
        _rows = CollectRows(app.OptionsFor(batch));

        Text = Caption;
        AsDialog(1080, 560, 820, 380);

        _grid.Use(_palette);
        _grid.SetHeights(26, 30);
        _grid.AddColumn(new() { Header = "Във файла", Width = 110, Get = r => r.Key, Tip = "Основна сметка / подсметка" });
        _grid.AddColumn(new() { Header = "Валута", Width = 72, Center = true, Get = r => r.Currency, Tip = "Валутата на сумите по сметката" });
        _grid.AddColumn(new() { Header = "Име", Width = 200, Fill = true, Get = r => r.Name });
        _grid.AddColumn(new() { Header = "Роля", Width = 150, Get = r => r.Role });
        _grid.AddColumn(new() { Header = "Документи", Width = 96, Right = true, Get = r => r.Documents.ToString(), SortKey = r => r.Documents });
        _grid.AddColumn(new()
        {
            Header = "Обща сметка", Width = 120, Get = r => r.Common,
            Tip = "Сметката в Делта Pro за сумите във всяка валута – тази от „Проверки → Сметки“.",
        });
        _grid.AddColumn(new()
        {
            Header = "✎ В Делта Pro", Width = 150, Get = r => r.Target,
            Tip = "Сметката за сумите в тази валута. Изтрийте, за да се върне общата.",
            Set = (r, v) =>
            {
                string target = AccountText.Normalise(v);
                if (target.Length == 0) target = r.Common;
                if (AccountCodes.Problem(target) is { } problem) return $"„{target}“ – {problem}.";
                r.Target = target;
                return null;
            },
        });
        _grid.StyleCell = StyleCell;
        _grid.BeforeEdit += _ => _undo.Push(Targets());
        _grid.UndoRequested += Undo;
        _grid.Edited += _ => RefreshButtons();
        _grid.SortRequested += () => _grid.SetRows(_rows);
        _grid.SetRows(_rows);

        bool hasClient = batch.ClientEik.Length > 0 || batch.ClientName.Length > 0;
        _onlyClient = new RadioButton
        {
            Text = hasClient ? $"Само за {(batch.ClientName.Length > 0 ? batch.ClientName : batch.ClientEik)}" : "Само за тази фирма (файлът не казва коя е)",
            AutoSize = true, Enabled = hasClient, Checked = hasClient, Margin = new Padding(3, 8, 12, 3), UseMnemonic = false,
        };
        _everybody = new RadioButton { Text = "За всички фирми", AutoSize = true, Checked = !hasClient, Margin = new Padding(3, 8, 3, 3) };

        _save.Use(_palette);
        _save.Click += (_, _) => Accept();
        var cancel = new FlatButton("Отказ", ButtonLook.Quiet);
        cancel.Use(_palette);
        cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        RefreshButtons();

        var note = Make.Text(
            "Файлът има една сметка за доставчик, клиент или каса, в каквато и да е валута, а в Делта Pro сметка във валута се води в една валута. " +
            "Напишете в „В Делта Pro“ сметката за сумите в съответната валута – например 431 в USD → 432; сумите по нея се записват с валутата. " +
            "Празно – общата сметка. Редовете във валута, различна от евро, са оцветени. " +
            "Както в Excel: копиране и поставяне (Ctrl+C, Ctrl+V), Delete, Ctrl+D, Ctrl+Z.",
            Theme.Muted, 1040);
        note.Margin = new Padding(12, 10, 12, 6);
        if (_rows.Count == 0) note.Text = "Във файла няма суми във валута, различна от евро.";

        var bar = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Padding = new Padding(8, 4, 8, 6), BackColor = Theme.Surface };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.Controls.Add(Make.Flow(_onlyClient, _everybody), 0, 0);
        var buttons = Make.Flow(cancel, _save);
        buttons.Anchor = AnchorStyles.Right;
        bar.Controls.Add(buttons, 1, 0);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(note, 0, 0);
        root.Controls.Add(_grid, 0, 1);
        root.Controls.Add(bar, 0, 2);
        Controls.Add(root);
        EndLayout();
    }

    /// <summary>
    /// The accounts with amounts in a currency other than the euro, each with every currency it has here:
    /// the accounts of the rows in the currency of their row, those of the partner and of the payment in
    /// the currency of the document.
    /// </summary>
    private List<Row> CollectRows(ConverterOptions options)
    {
        bool purchase = _batch.Kind.IsPurchaseSide();
        var found = new List<(string Account, string Analytic, string Currency, bool FromFile, string Name, string Role, OperationDocument Doc)>();
        foreach (var doc in _batch.Documents)
        {
            foreach (var line in doc.Lines.Where(l => l.Account.Length > 0))
                found.Add((line.Account, line.Analytic, doc.CurrencyOf(line), true,
                    line.AnalyticName.Length > 0 ? line.AnalyticName : line.AccountName, purchase ? "разход / актив" : "приход", doc));

            string currency = doc.DocumentCurrency;
            if (currency.Length == 0) continue;   // rows in several currencies: the partner is in none of them
            if (doc.CounterAccount.Length > 0)
                found.Add((doc.CounterAccount, "", currency, true, purchase ? "Доставчици" : "Клиенти", purchase ? "доставчик" : "клиент", doc));

            bool cashInFile = doc.CashAccount.Length > 0;
            string cash = cashInFile ? doc.CashAccount : options.DefaultCashAccount;
            if (doc.IsCash && options.General.CashRows && cash.Length > 0)
                found.Add((cash, "", currency, cashInFile, "Каса", "плащане в брой", doc));
        }

        var inCurrency = found.Where(f => f.Currency != Currencies.Euro)
            .Select(f => AccountText.Join(f.Account, f.Analytic)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return found
            .Where(f => inCurrency.Contains(AccountText.Join(f.Account, f.Analytic)))
            .GroupBy(f => (Key: AccountText.Join(f.Account, f.Analytic).ToUpperInvariant(), f.Currency))
            .OrderBy(g => g.Key.Key, StringComparer.Ordinal)
            .ThenBy(g => g.Key.Currency == Currencies.Euro ? "" : g.Key.Currency, StringComparer.Ordinal)
            .Select(g =>
            {
                var first = g.First();
                bool fromFile = g.Any(f => f.FromFile);
                string target = AccountCodes.Format(first.Account, first.Analytic, options, first.Currency, fromFile);
                return new Row
                {
                    Account = first.Account, Analytic = first.Analytic, Currency = first.Currency, FromFile = fromFile,
                    Name = g.Select(f => f.Name).FirstOrDefault(n => n.Length > 0) ?? "",
                    Role = string.Join(", ", g.Select(f => f.Role).Distinct()),
                    Documents = g.Select(f => f.Doc).Distinct().Count(),
                    Common = AccountCodes.Format(first.Account, first.Analytic, options, "", fromFile),
                    Original = target, Target = target,
                };
            })
            .ToList();
    }

    private void StyleCell(Row row, int column, DataGridViewCellStyle style)
    {
        if (column == TargetColumn)
        {
            style.Font = Theme.Bold;
            style.BackColor = row.Changed ? Theme.WarningBack : _palette.Soft;
            if (row.Target != row.Common) style.ForeColor = Theme.EditedInk;
            return;
        }

        if (row.IsEuro) return;
        style.BackColor = Theme.CurrencyBack;
        if (column != CurrencyColumn) return;
        style.Font = Theme.Bold;
        style.ForeColor = Theme.CurrencyInk;
    }

    private string[] Targets() => _rows.Select(r => r.Target).ToArray();

    // Ctrl+Z: back to before the last change – typing, pasting, Delete, Ctrl+D – one at a time.
    private void Undo()
    {
        _grid.EndEdit();
        while (_undo.TryPop(out var before))
        {
            if (before.SequenceEqual(Targets())) continue;   // a change that was refused
            for (int i = 0; i < _rows.Count; i++) _rows[i].Target = before[i];
            break;
        }

        _grid.Invalidate();
        RefreshButtons();
    }

    private void RefreshButtons() => _save.Enabled = _rows.Any(r => r.Changed);

    private void Accept()
    {
        _grid.EndEdit();
        if (!_rows.Any(r => r.Changed)) return;

        var general = _app.Settings.General;
        var format = _app.OptionsFor(_batch).Format;
        var client = _onlyClient.Checked
            ? _app.Clients.FindOrNew(_batch.ClientEik, _batch.ClientName)
            : _app.Clients.Find(_batch.ClientEik, _batch.ClientName);   // what it has wins over the common

        foreach (var row in _rows.Where(r => r.Changed))
        {
            // Without anything of its own, then with what still differs – as on „Сметки".
            client?.CurrencyAccounts.Remove(row.Key, row.Currency);
            if (!_onlyClient.Checked) general.CurrencyAccounts.Remove(row.Key, row.Currency);

            var options = new ConverterOptions(general, client, format);
            if (AccountCodes.Format(row.Account, row.Analytic, options, row.Currency, row.FromFile) != row.Target)
                (_onlyClient.Checked ? client!.CurrencyAccounts : general.CurrencyAccounts).Set(row.Key, row.Currency, row.Target);
        }

        string? problem = _app.Save();
        if (client != null) problem = _app.Save(client) ?? problem;
        if (problem != null) Dialogs.Warning(this, "Настройките не можаха да бъдат записани", problem);
        _app.RaiseSettingsChanged();
        DialogResult = DialogResult.OK;
    }
}
