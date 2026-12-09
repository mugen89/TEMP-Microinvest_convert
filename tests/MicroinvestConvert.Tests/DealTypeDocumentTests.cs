using System.Globalization;
using System.Text.RegularExpressions;
using MicroinvestConvert.Core.Formats;
using MicroinvestConvert.Core.Model;
using MicroinvestConvert.Core.Nomenclature;
using MicroinvestConvert.Core.Output;
using MicroinvestConvert.Core.Rules;
using MicroinvestConvert.Core.Settings;
using static MicroinvestConvert.Tests.TestSheet;

namespace MicroinvestConvert.Tests;

/// <summary>
/// Deal_Type.md is what an accountant confirms, so what it says has to be what the program
/// does: its tables are read and compared with the engine.
/// </summary>
public class DealTypeDocumentTests
{
    private static readonly CultureInfo Bulgarian = CultureInfo.GetCultureInfo("bg-BG");
    private static readonly string[] Lines = File.ReadAllLines(FindDocument());

    private static string FindDocument()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
        {
            string path = Path.Combine(folder.FullName, "Deal_Type.md");
            if (File.Exists(path)) return path;
        }

        throw new FileNotFoundException("Deal_Type.md");
    }

    // A bar inside a cell is written as \|.
    private static string[] Cells(string line) =>
        Regex.Split(line.Trim().Trim('|'), @"(?<!\\)\|").Select(c => c.Trim().Replace("**", "").Replace(@"\|", "|")).ToArray();

    private static string[] Row(string id) => Cells(Lines.Single(l => l.StartsWith($"| {id} |", StringComparison.Ordinal)));

    // A row of a table of examples (A, B, N, O), by the start of its first cell.
    private static string[] Written(string start)
    {
        string[] cells = Cells(Lines.Single(l => l.StartsWith("| " + start, StringComparison.Ordinal)));
        return cells.Skip(1).Select(c => c == "празно" ? "" : c.Trim('`')).ToArray();
    }

    [Fact]
    public void The_version_is_the_one_of_the_program() =>
        Assert.Contains(Lines, l => l.Contains($"Версия {App.AppInfo.VersionText} "));

    [Fact]
    public void The_table_of_deal_types_is_the_nomenclature()
    {
        foreach (var deal in DealTypes.All)
        {
            string[] cells = Cells(Lines.First(l => l.StartsWith($"| {deal.Code} |", StringComparison.Ordinal)));
            Assert.Equal(deal.Name, cells[1]);
            Assert.Equal(deal.LedgerText, cells[2]);
            Assert.Equal(deal.Vies.ToString(CultureInfo.InvariantCulture), cells[3]);   // never empty, purchases too
        }
    }

    [Theory]
    [InlineData("П1", "AB", "без Дан. Кредит")]
    [InlineData("П3", "AE", "частичен Дан. Кредит")]
    [InlineData("П4", "AG", "без Дневник Покупки")]
    public void The_purchase_columns_give_the_documented_deal_type(string id, string column, string treatment)
    {
        string[] cells = Row(id);
        Assert.StartsWith(column, cells[1]);

        (string, object?)[] values = column == "AG"
            ? [("AC", "-"), ("AD", "-"), ("AG", "ДА"), ("Z", treatment)]
            : [("AC", "-"), ("AD", "-"), (column, 100d), ("Z", treatment)];
        var doc = new TestSheet(Layout.Purchases).Purchase(1d, "1", 100, 0, values).Single();
        Assert.Equal(cells[4], doc.Segments[0].DealType.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void The_sale_columns_give_the_documented_deal_type_and_vies()
    {
        for (int i = 1; i <= 8; i++)
        {
            string[] cells = Row("ПР" + i);
            string column = Regex.Match(cells[1], "^[A-Z]+").Value;
            var segment = new TestSheet(Layout.Sales).Sale(1d, "1", 100, 0, (column, 100d)).Single().Segments[0];

            Assert.Equal(cells[3], segment.DealType.ToString(CultureInfo.InvariantCulture));
            Assert.Equal(cells[4], segment.Vies.ToString(CultureInfo.InvariantCulture));
            int ledger = LedgerBuckets.SalesLedgerColumn(segment.Lines[0].Bucket);
            Assert.StartsWith("к. " + ledger, cells[2]);
            Assert.StartsWith(ledger.ToString(CultureInfo.InvariantCulture), DealTypes.Get(segment.DealType).LedgerColumns);
        }
    }

    [Fact]
    public void The_examples_of_the_vat_check_come_out_as_written()
    {
        var examples = Lines.Select(l => Regex.Match(l, @"^\| ([\d ]+,\d\d) \| ([\d ]+,\d\d) \| (\d+%) \| .* \| (\d)( ⚠)? \|$"))
            .Where(m => m.Success).ToList();
        Assert.Equal(7, examples.Count);

        foreach (var m in examples)
        {
            decimal @base = decimal.Parse(m.Groups[1].Value, NumberStyles.Number, Bulgarian);
            decimal vat = decimal.Parse(m.Groups[2].Value, NumberStyles.Number, Bulgarian);
            var doc = new TestSheet(Layout.Purchases).Purchase(1d, "1", @base, vat, ("W", m.Groups[3].Value)).Single();

            Assert.Equal(m.Groups[4].Value, doc.Segments[0].DealType.ToString(CultureInfo.InvariantCulture));
            Assert.Equal(m.Groups[5].Success, doc.HasWarnings);
        }
    }

    [Fact]
    public void The_examples_of_rows_come_out_as_written()
    {
        static string[] Built(TestSheet sheet)
        {
            var batch = sheet.Read();
            new DocumentProcessor(ConverterOptions.Default).Process(batch);
            var row = OperationRows.Build(batch, ConverterOptions.Default)[0];
            return [row.Cells[0], row.Cells[1], row.Cells[OperationsLayout.DealType], row.Cells[OperationsLayout.Vies]];
        }

        Assert.Equal(Written("100,00 + 20% ДДС"), Built(new TestSheet(Layout.Purchases).Purchase(1d, "1", 100, 20)));
        Assert.Equal(Written("100,00 + 20%, 50,00 + 9%"), Built(new TestSheet(Layout.Purchases)
            .Purchase(1d, "1", 100, 20)
            .Purchase(1d, "1", 50, 4.50m, ("W", "9%"), ("K", "602"), ("M", "1"))
            .Purchase(1d, "1", 30, 0, ("W", "0%"), ("K", "609"), ("M", "2"))));
        Assert.Equal(Written("без данъчен кредит, 120,00"), Built(new TestSheet(Layout.Purchases)
            .Purchase(1d, "1", 100, 20, ("K", "609"), ("M", "3"), ("AB", 120d), ("AC", "-"), ("AD", "-"))));
        Assert.Equal(Written("кредитно известие |"), Built(new TestSheet(Layout.Purchases)
            .Purchase(1d, "1", -4.80m, -0.96m, ("B", "КИ"), ("C", 3d))));

        Assert.Equal(Written("375,00 + 20% ДДС"), Built(new TestSheet(Layout.Sales).Sale(1d, "1", 375, 75, ("AB", 375d), ("AC", 75d))));
        Assert.Equal(Written("100,00 + 20% и 100,00 + 9%"), Built(new TestSheet(Layout.Sales)
            .Sale(1d, "1", 100, 20, ("K", "702"), ("AB", 100d), ("AC", 20d))
            .Sale(1d, "1", 100, 9, ("K", "703"), ("AD", 100d), ("AE", 9d))));
        Assert.Equal(Written("ВОД 470,00"), Built(new TestSheet(Layout.Sales).Sale(1d, "1", 470, 0, ("K", "702"), ("AF", 470d))));
        Assert.Equal(Written("услуга към ЕС 130,00"), Built(new TestSheet(Layout.Sales).Sale(1d, "1", 130, 0, ("AI", 130d))));

        Assert.Equal(Written("фактура от чужбина, 100,00 USD"), Built(new TestSheet(Layout.Foreign).Invoice(1d, "1", 100, "USD", 86.27m)));
        Assert.Equal(Written("кредитно известие от чужбина"), Built(new TestSheet(Layout.Foreign)
            .Invoice(1d, "1", -50, "EUR", -50, ("B", "КИ"), ("C", 3d))));
    }

    [Fact]
    public void The_examples_of_a_client_format_come_out_as_written()
    {
        static string[] Built(Client1Sheet sheet)
        {
            var format = new Client1Format();
            var settings = format.Defaults();
            var batch = FormatReader.Read(format, [("файл.xlsx", [sheet.ToSheet()])], settings);
            var options = new ConverterOptions(new ConverterSettings(), null, settings);
            new DocumentProcessor(options).Process(batch);
            Assert.False(batch.Documents[0].HasWarnings);   // ДФ1: the deal type is the setting's
            var row = OperationRows.Build(batch, options)[0];
            return [row.Cells[0], row.Cells[1], row.Cells[OperationsLayout.DealType], row.Cells[OperationsLayout.Vies]];
        }

        Assert.Equal(Written("фактура на Client_1"), Built(new Client1Sheet().Invoice(1d, "Тест ООД", SupplierEik, SupplierVat, 100, 20, 5, 1)));
        Assert.Equal(Written("кредитно известие на Client_1"), Built(new Client1Sheet(creditNotes: true)
            .CreditNote(2d, 1d, "Тест ООД", SupplierEik, SupplierVat, -10, -2)));
    }

    [Theory]
    [InlineData("| покупка за 1 000,00 + 20% USD, 1 EUR = 1,25 USD |", "USD", 0, "", "")]
    [InlineData("| плащането ѝ в брой |", "USD", 1, "", "")]
    [InlineData("| същата, сметка 401 отбелязана с EUR |", "USD", 0, "EUR", "")]
    [InlineData("| същата, въведен курс 1,28 |", "USD", 0, "", "1,28")]
    [InlineData("| покупка за 1 000,00 + 20% BGN |", "BGN", 0, "", "")]
    public void The_examples_of_currency_come_out_as_written(string start, string currency, int row, string mark, string typed)
    {
        var settings = new ConverterSettings();
        if (mark.Length > 0) settings.AccountCurrencies["401"] = mark;
        var options = new ConverterOptions(settings);
        var batch = new TestSheet(Layout.Purchases).Purchase(1d, "1", 1000, 200, ("T", currency), ("AH", "В брой"), ("AJ", "501")).Read();
        if (typed.Length > 0) Assert.True(batch.Documents[0].TrySet(DocField.Rate, typed, out _));
        new DocumentProcessor(options, new SomeRates().Add("USD", "10.06.2026", 1.25m)).Process(batch);
        string[] cells = OperationRows.Build(batch, options)[row].Cells;

        string line = Lines.Single(l => l.StartsWith(start, StringComparison.Ordinal));
        Assert.Equal(Regex.Matches(line, "`([^`]*)`").Select(m => m.Groups[1].Value.Replace(@"\|", "|")),
            [cells[OperationsLayout.Amounts], cells[OperationsLayout.Accounts], cells[OperationsLayout.DealType], cells[OperationsLayout.Vies]]);
    }

    [Theory]
    [InlineData("| покупка 100,00 + 20% по 3021 и подсметка 8 |", false, "", 0)]
    [InlineData("| същата, само първите 3 цифри |", true, "", 0)]
    [InlineData("| покупка за 1 000,00 + 20% USD, 401 в USD → 402 |", false, "USD", 0)]
    [InlineData("| плащането ѝ в брой, 501 в USD → 502 |", false, "USD", 1)]
    public void The_examples_of_accounts_come_out_as_written(string start, bool trim, string currency, int row)
    {
        var settings = new ConverterSettings { TrimAccounts = trim };
        settings.CurrencyAccounts.Set("401", "USD", "402");
        settings.CurrencyAccounts.Set("501", "USD", "502");
        var options = new ConverterOptions(settings);
        var sheet = currency.Length > 0
            ? new TestSheet(Layout.Purchases).Purchase(1d, "1", 1000, 200, ("T", currency), ("AH", "В брой"), ("AJ", "501"))
            : new TestSheet(Layout.Purchases).Purchase(1d, "1", 100, 20, ("K", "3021"), ("M", "8"));
        var batch = sheet.Read();
        new DocumentProcessor(options, new SomeRates().Add("USD", "10.06.2026", 1.25m)).Process(batch);
        string[] cells = OperationRows.Build(batch, options)[row].Cells;

        string line = Lines.Single(l => l.StartsWith(start, StringComparison.Ordinal));
        Assert.Equal(Regex.Matches(line, "`([^`]*)`").Select(m => m.Groups[1].Value.Replace(@"\|", "|")),
            [cells[OperationsLayout.Amounts], cells[OperationsLayout.Accounts], cells[OperationsLayout.DealType], cells[OperationsLayout.Vies]]);
    }

    [Fact]
    public void The_vies_of_every_row_is_one_unless_a_sale_says_otherwise()
    {
        Assert.Contains("никога не е празна", string.Join("\n", Lines));
        Assert.DoesNotContain(Lines, l => l.StartsWith("| празно |", StringComparison.Ordinal));
        Assert.Equal(["`1`", "`1`"], Row("VIES (O)")[1..]);
    }

    [Fact]
    public void The_fixed_rate_of_the_lev_is_the_documented_one() =>
        Assert.Contains($"1 EUR = {Core.Exchange.Currencies.LevaPerEuro.ToString(Bulgarian)} BGN", Row("Вл6")[2]);

    [Fact]
    public void A_foreign_supplier_outside_the_ledger_is_written_and_warned_about()
    {
        Assert.StartsWith("вид 3 с предупреждение", Row("П17")[2]);
        var doc = new TestSheet(Layout.Purchases)
            .Purchase(1d, "1", 100, 0, ("AC", "-"), ("AD", "-"), ("AG", "ДА"), ("J", "DE123456789")).Single();
        Assert.Equal(("3", true, true), (doc.Deals(), doc.WillExport, doc.HasWarnings));
    }

    [Fact]
    public void The_vat_accounts_and_the_differences_are_the_defaults()
    {
        var settings = new ConverterSettings();
        Assert.Contains(Lines, l => l.Contains($"| ДДС при покупки | **{settings.PurchaseVatAccount}** |"));
        Assert.Contains(Lines, l => l.Contains($"| ДДС при продажби | **{settings.SaleVatAccount}** |"));
        Assert.Contains(Lines, l => l.Contains(
            $"**{settings.TolerancePerDocument.ToString("0.00", Bulgarian)}** за документ и **{settings.TolerancePerLine.ToString("0.00", Bulgarian)}** за отделен ред"));
    }
}
