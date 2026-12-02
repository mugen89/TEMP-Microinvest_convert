using MicroinvestConvert.App.Ui;
using MicroinvestConvert.Core.Formats;
using MicroinvestConvert.Core.Model;
using MicroinvestConvert.Core.Nomenclature;
using MicroinvestConvert.Core.Rules;
using MicroinvestConvert.Core.Settings;
using MicroinvestConvert.Core.Values;

namespace MicroinvestConvert.App.Forms;

/// <summary>
/// The settings of a client format: what its files do not say. The accounts of the partner and of
/// every amount, the VAT apart from them, the texts and the deal type of the documents, and how a
/// person without an ЕИК is written.
/// </summary>
internal sealed class FormatSettingsForm : AppForm
{
    private readonly AppState _app;
    private readonly IClientFormat _format;
    private readonly bool _sale;

    private readonly TextBox _name = Make.TextBox(220);
    private readonly TextBox _counter = Make.TextBox(110);
    private readonly Dictionary<string, TextBox> _accounts = [];
    private readonly TextBox _vat = Make.TextBox(110);
    private readonly ComboBox _vatLines = Make.Combo(330,
        "Както в „Настройки → Файл“", "Общо за документа (7021;7031;4532)", "След всяка сметка (7021;4532;7031;4532)");
    private readonly ComboBox _deal = Make.Combo(330);
    private readonly List<int> _dealCodes = [0];
    private readonly TextBox _reason = Make.TextBox(330);
    private readonly TextBox _creditReason = Make.TextBox(330, "като основанието");
    private readonly ComboBox _rounding = Make.Combo(330,
        "Всяка сума поотделно – като при ръчния импорт", "Общата сума на документа остава като във файла");
    private readonly TextBox _personName = Make.TextBox(220, "името от файла");
    private readonly TextBox _personEik = Make.TextBox(120);
    private readonly TextBox _personVat = Make.TextBox(120);
    private readonly CheckBox _eikAsVat = Make.Check("Фирма без ДДС номер: ЕИК и в кол. F (ДДС номер)");

    /// <summary>What was saved.</summary>
    public FormatSettings? Result { get; private set; }

    public FormatSettingsForm(AppState app, IClientFormat format)
    {
        _app = app;
        _format = format;
        _sale = format.Kind == OperationKind.Sale;

        Text = $"Настройки на „{ClientFormats.Title(format, app.FormatSettingsOf(format))}“";
        AsDialog(700, 640, 620, 480);

        foreach (var deal in DealTypes.ChoicesFor(_sale ? DealSide.Sale : DealSide.Purchase))
        {
            _dealCodes.Add(deal.Code);
            _deal.Items.Add(deal.Label);
        }

        _deal.Items.Insert(0, "По правилата – както при AI Accounting");
        _deal.DropDownWidth = 460;
        foreach (var amount in format.Amounts) _accounts[amount.Key] = Make.TextBox(110);
        Show(app.FormatSettingsOf(format));

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(14, 10, 14, 10), BackColor = Theme.Surface,
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Line(body, Make.Text(format.Description, Theme.Muted, 620));

        Heading(body, "Настройка");
        Row(body, "Име", _name, "Така се вижда в менюто с настройки");

        string partner = _sale ? "клиента" : "доставчика";
        Heading(body, "Сметки – дебит и кредит");
        Row(body, (_sale ? "Дт – сметка на " : "Кт – сметка на ") + partner, _counter, "кол. B, срещу сумите");
        foreach (var amount in format.Amounts)
            Row(body, (_sale ? "Кт – " : "Дт – ") + amount.Title.ToLowerInvariant(), _accounts[amount.Key], "");

        Heading(body, "ДДС");
        Row(body, "Сметка за ДДС", _vat, "празно – от „Настройки → ДДС сметки“ (" +
                                          (_sale ? app.Settings.General.SaleVatAccount : app.Settings.General.PurchaseVatAccount) + ")");
        Row(body, "ДДС в кол. A", _vatLines, "");

        Heading(body, "Документи");
        Row(body, "Вид сделка (кол. N)", _deal, "");
        Row(body, "Основание (кол. K)", _reason, "");
        Row(body, "При кредитно известие", _creditReason, "");
        Row(body, "Суми", _rounding, "");
        Line(body, Make.Text("Програмата на клиента записва сумите с повече от два знака след десетичната запетая. " +
                             "Поотделно: основата и ДДС на всяка сума се закръгляват – сборът може да се различи с 0,01 от общата сума. " +
                             "Общата сума: ДДС се закръглява веднъж, а основата допълва до общата сума на документа.", Theme.Muted, 620));

        Heading(body, "Физически лица – без ЕИК във файла");
        Row(body, "Име (кол. D)", _personName, "");
        Row(body, "ЕИК (кол. E)", _personEik, "");
        Row(body, "ДДС № (кол. F)", _personVat, "");
        Line(body, _eikAsVat);

        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Surface };
        scroll.Controls.Add(body);

        var defaults = new FlatButton("Стандартни", ButtonLook.Quiet);
        defaults.Click += (_, _) => Show(format.Defaults());
        var save = new FlatButton("Запази", ButtonLook.Primary);
        save.Click += (_, _) => Accept();
        var cancel = new FlatButton("Отказ", ButtonLook.Quiet);
        cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        AcceptButton = save;
        CancelButton = cancel;

        var buttons = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Padding = new Padding(8) };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttons.Controls.Add(defaults, 0, 0);
        buttons.Controls.Add(Make.Flow(cancel, save), 1, 0);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(scroll, 0, 0);
        root.Controls.Add(buttons, 0, 1);
        Controls.Add(root);
        EndLayout();
    }

    private static void Heading(TableLayoutPanel table, string text)
    {
        var label = Make.Label(text, font: Theme.Heading);
        label.Margin = new Padding(3, 14, 3, 4);
        Line(table, label);
    }

    private static void Line(TableLayoutPanel table, Control control)
    {
        table.Controls.Add(control, 0, table.RowCount);
        table.SetColumnSpan(control, 2);
        table.RowCount++;
    }

    // The hint stands right after its field.
    private static void Row(TableLayoutPanel table, string label, Control input, string hint)
    {
        table.Controls.Add(Make.Label(label), 0, table.RowCount);
        if (hint.Length > 0)
        {
            var text = Make.Label(hint, Theme.Muted);
            text.Margin = new Padding(6, 7, 3, 3);
            var cell = Make.Flow(input, text);
            cell.Margin = Padding.Empty;
            table.Controls.Add(cell, 1, table.RowCount);
        }
        else
        {
            table.Controls.Add(input, 1, table.RowCount);
        }

        table.RowCount++;
    }

    private void Show(FormatSettings settings)
    {
        _name.Text = settings.Name;
        _counter.Text = settings.CounterAccount;
        foreach (var amount in _format.Amounts) _accounts[amount.Key].Text = settings.AccountOf(amount);
        _vat.Text = settings.VatAccount;
        _vatLines.SelectedIndex = settings.VatLines switch
        {
            VatLines.PerDealType => 1,
            VatLines.PerAccount => 2,
            _ => 0,
        };
        _deal.SelectedIndex = Math.Max(0, _dealCodes.IndexOf(settings.DealType));
        _reason.Text = settings.Reason;
        _creditReason.Text = settings.CreditNoteReason;
        _rounding.SelectedIndex = settings.RoundEachAmount ? 0 : 1;
        _personName.Text = settings.Person.Name;
        _personEik.Text = settings.Person.Eik;
        _personVat.Text = settings.Person.VatNumber;
        _eikAsVat.Checked = settings.EikAsVatNumber;
    }

    private void Accept()
    {
        var accounts = new List<(string Name, TextBox Box, bool Required)> { (_sale ? "Дт" : "Кт", _counter, true) };
        accounts.AddRange(_format.Amounts.Select(a => (a.Title, _accounts[a.Key], true)));
        accounts.Add(("ДДС", _vat, false));
        foreach (var (name, box, required) in accounts)
        {
            string value = AccountText.Normalise(box.Text);
            if (value.Length == 0 && !required) continue;
            if (value.Length == 0)
            {
                Dialogs.Warning(this, $"Липсва сметка – {name}", "Всяка сума трябва да има сметка.");
                box.Focus();
                return;
            }

            if (AccountCodes.Problem(value) is not { } problem) continue;
            Dialogs.Warning(this, $"Неправилна сметка – {name}", $"„{value}“ {problem}.");
            box.Focus();
            return;
        }

        var settings = new FormatSettings
        {
            Name = CellValues.Clean(_name.Text),
            CounterAccount = AccountText.Normalise(_counter.Text),
            Accounts = _format.Amounts.ToDictionary(a => a.Key, a => AccountText.Normalise(_accounts[a.Key].Text), StringComparer.OrdinalIgnoreCase),
            VatAccount = AccountText.Normalise(_vat.Text),
            VatLines = _vatLines.SelectedIndex switch
            {
                1 => VatLines.PerDealType,
                2 => VatLines.PerAccount,
                _ => null,
            },
            DealType = _dealCodes[Math.Max(0, _deal.SelectedIndex)],
            Reason = CellValues.Clean(_reason.Text),
            CreditNoteReason = CellValues.Clean(_creditReason.Text),
            RoundEachAmount = _rounding.SelectedIndex == 0,
            Person = new PersonPartner
            {
                Name = CellValues.Clean(_personName.Text),
                Eik = CellValues.Clean(_personEik.Text),
                VatNumber = CellValues.Clean(_personVat.Text).ToUpperInvariant(),
            },
            EikAsVatNumber = _eikAsVat.Checked,
        };

        if (_app.Save(_format, settings) is { } failure)
            Dialogs.Warning(this, "Настройките не можаха да бъдат записани", failure);
        Result = settings;
        DialogResult = DialogResult.OK;
    }
}
