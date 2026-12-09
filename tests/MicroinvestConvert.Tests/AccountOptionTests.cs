using MicroinvestConvert.Core.Formats;
using MicroinvestConvert.Core.Model;
using MicroinvestConvert.Core.Output;
using MicroinvestConvert.Core.Rules;
using MicroinvestConvert.Core.Settings;
using MicroinvestConvert.Core.Source;
using NPOI.HSSF.UserModel;
using NPOI.SS.UserModel;
using static MicroinvestConvert.Tests.TestSheet;

namespace MicroinvestConvert.Tests;

/// <summary>
/// What the user can do about the accounts of the file (1.4.0): cut the main account to three digits,
/// and send the amounts of an account in one currency to another account.
/// </summary>
public class AccountOptionTests
{
    private static readonly SomeRates Dollar = new SomeRates().Add("USD", "10.06.2026", 1.25m);

    private static ConverterSettings ByCurrency(params (string Account, string Currency, string Target)[] entries)
    {
        var settings = new ConverterSettings();
        foreach (var (account, currency, target) in entries) settings.CurrencyAccounts.Set(account, currency, target);
        return settings;
    }

    private static List<OperationRow> Rows(TestSheet sheet, ConverterSettings settings, ClientSettings? client = null)
    {
        var options = new ConverterOptions(settings, client);
        var batch = sheet.Read();
        new DocumentProcessor(options, Dollar).Process(batch);
        return OperationRows.Build(batch, options);
    }

    // ----- three digits -----

    [Theory]
    [InlineData("3021", "302")]
    [InlineData("302", "302")]
    [InlineData("30", "30")]
    [InlineData("4111/1", "411/1")]
    [InlineData("A1234", "A1234")]
    [InlineData("60А1", "60А1")]   // a Cyrillic letter: not an account of digits
    public void Only_a_main_account_of_more_than_three_digits_is_cut(string main, string expected) =>
        Assert.Equal(expected, AccountCodes.Trim(main));

    [Fact]
    public void Cut_to_three_digits_the_sub_account_stays()
    {
        var trim = new ConverterOptions(new ConverterSettings { TrimAccounts = true });
        Assert.Equal(("302/8", "411", "3021/8"), (AccountCodes.Format("3021", "8", trim), AccountCodes.Format("4111", "", trim),
            AccountCodes.Format("3021", "8", ConverterOptions.Default)));
        Assert.Equal("5011", AccountCodes.Format("5011", "", trim, fromFile: false));   // typed in the settings
    }

    [Fact]
    public void What_the_user_wrote_wins_over_the_cut()
    {
        var options = new ConverterOptions(new ConverterSettings { TrimAccounts = true, Accounts = { ["3021/8"] = "3021/8", ["4111"] = "411/9" } });
        Assert.Equal(("3021/8", "411/9/2", "302/9"),
            (AccountCodes.Format("3021", "8", options), AccountCodes.Format("4111", "2", options), AccountCodes.Format("3021", "9", options)));
    }

    [Fact]
    public void A_client_can_have_it_otherwise_and_a_client_format_never_cuts()
    {
        var general = new ConverterSettings { TrimAccounts = true };
        Assert.True(new ConverterOptions(general).TrimAccounts);
        Assert.True(new ConverterOptions(general, new ClientSettings()).TrimAccounts);   // as for everybody
        Assert.False(new ConverterOptions(general, new ClientSettings { TrimAccounts = false }).TrimAccounts);
        Assert.True(new ConverterOptions(new ConverterSettings(), new ClientSettings { TrimAccounts = true }).TrimAccounts);
        Assert.False(new ConverterOptions(general, null, new Client1Format().Defaults()).TrimAccounts);
    }

    [Fact]
    public void Every_account_of_the_file_is_cut_but_not_the_cash_account_of_the_settings()
    {
        var settings = new ConverterSettings { TrimAccounts = true, DefaultCashAccount = "5012" };
        var inFile = new TestSheet(Layout.Purchases)
            .Purchase(1d, "1", 100, 20, ("K", "3021"), ("M", "8"), ("AI", "4011"), ("AH", "В брой"), ("AJ", "5011")).Single(settings);
        Assert.Equal(("302/8;453/1", "401", "501"), (inFile.Accounts(), inFile.CounterAccountOut, inFile.CashAccountOut));

        var typed = new TestSheet(Layout.Purchases).Purchase(1d, "1", 100, 20, ("AH", "В брой")).Single(settings);
        Assert.Equal("5012", typed.CashAccountOut);

        var sale = new TestSheet(Layout.Sales).Sale(1d, "1", 100, 20, ("K", "7031"), ("AB", 100d), ("AC", 20d), ("AM", "4111")).Single(settings);
        Assert.Equal(("703;453/2", "411"), (sale.Accounts(), sale.CounterAccountOut));
    }

    // ----- an account for a currency -----

    [Fact]
    public void An_account_goes_elsewhere_for_the_amounts_in_one_currency()
    {
        var settings = ByCurrency(("401", "usd", "402"), ("601/5", "USD", "601/6"));
        var inDollars = new TestSheet(Layout.Purchases).Purchase(1d, "1", 1000, 200, ("T", "USD")).Single(settings, rates: Dollar);
        Assert.Equal(("601/6;453/1", "402"), (inDollars.Accounts(), inDollars.CounterAccountOut));

        var inEuro = new TestSheet(Layout.Purchases).Purchase(1d, "1", 100, 20).Single(settings);
        Assert.Equal(("601/5;453/1", "401"), (inEuro.Accounts(), inEuro.CounterAccountOut));

        // For the account alone, its sub-account follows.
        Assert.Equal("602/5", AccountCodes.Format("601", "5", new ConverterOptions(ByCurrency(("601", "USD", "602"))), "USD"));
    }

    [Fact]
    public void The_choice_for_the_currency_comes_first_and_the_client_before_everybody()
    {
        var general = ByCurrency(("401", "USD", "402"), ("4012", "USD", "4012"));
        general.Accounts["401"] = "401/1";
        general.TrimAccounts = true;
        var client = new ClientSettings();
        client.CurrencyAccounts.Set("401", "USD", "404");

        Assert.Equal("402", AccountCodes.Format("401", "", new ConverterOptions(general), "USD"));
        Assert.Equal("404", AccountCodes.Format("401", "", new ConverterOptions(general, client), "USD"));
        Assert.Equal("401/1", AccountCodes.Format("401", "", new ConverterOptions(general, client), "EUR"));
        Assert.Equal(("4012", "401"), (AccountCodes.Format("4012", "", new ConverterOptions(general), "USD"),
            AccountCodes.Format("4012", "", new ConverterOptions(general), "EUR")));
    }

    [Fact]
    public void The_partner_and_the_payment_are_in_the_currency_of_the_document()
    {
        var rows = Rows(new TestSheet(Layout.Purchases).Purchase(1d, "1", 1000, 200, ("T", "USD"), ("AH", "В брой"), ("AJ", "501")),
            ByCurrency(("401", "USD", "402"), ("501", "USD", "502")));
        Assert.Equal(("601/5;453/1-402", "402-502"), (rows[0].Cells[OperationsLayout.Accounts], rows[1].Cells[OperationsLayout.Accounts]));
        Assert.Equal("960 (1200|0.8|0.8)", rows[1].Cells[OperationsLayout.Amounts]);
    }

    [Fact]
    public void In_a_document_in_several_currencies_the_partner_keeps_its_account()
    {
        var settings = ByCurrency(("401", "USD", "402"), ("601/5", "USD", "601/6"));
        var doc = new TestSheet(Layout.Purchases)
            .Purchase(1d, "1", 1000, 200, ("T", "USD"))
            .Purchase(1d, "1", 50, 10, ("K", "602"))
            .Single(settings, rates: Dollar);
        Assert.Equal("401", doc.CounterAccountOut);
        Assert.Equal(["601/6", "602/5"], doc.Segments.Select(s => s.Account).Where(a => a != "453/1").Distinct());
    }

    [Fact]
    public void An_account_for_a_currency_is_kept_in_it_also_when_everything_else_is_in_euro()
    {
        var settings = ByCurrency(("401", "USD", "402"));
        settings.CurrencyAmounts = CurrencyAmounts.EuroOnly;
        var sheet = new TestSheet(Layout.Purchases).Purchase(1d, "1", 1000, 200, ("T", "USD"));
        Assert.Equal("800 (1000|0.8|0.8);160 (200|0.8|0.8)", Rows(sheet, settings)[0].Cells[OperationsLayout.Amounts]);
        Assert.False(sheet.Single(settings, rates: Dollar).Has(IssueCode.AccountCurrency));

        Assert.Equal("800;160", Rows(sheet, new ConverterSettings { CurrencyAmounts = CurrencyAmounts.EuroOnly })[0].Cells[OperationsLayout.Amounts]);
    }

    [Fact]
    public void An_account_for_leva_takes_the_amounts_in_euro_only()
    {
        var row = Rows(new TestSheet(Layout.Purchases).Purchase(1d, "1", 1000, 200, ("T", "BGN")), ByCurrency(("401", "BGN", "401/9")))[0];
        Assert.Equal(("511.29;102.26", "601/5;453/1-401/9"), (row.Cells[OperationsLayout.Amounts], row.Cells[OperationsLayout.Accounts]));
    }

    [Fact]
    public void The_list_keeps_one_target_for_an_account_in_a_currency()
    {
        var list = new List<CurrencyAccount>();
        list.Set(" 431 ", "usd", "432");
        list.Set("431", "USD", "439");
        list.Set("431", "EUR", "431/1");
        Assert.Equal(["431 USD 439", "431 EUR 431/1"], list.Select(e => $"{e.Account} {e.Currency} {e.Target}"));
        Assert.Equal(("439", null), (list.Find("431", "usd"), list.Find("431", "GBP")));

        list.Set("431", "USD", "");   // an empty one takes it away
        Assert.True(list.Remove("431", "EUR"));
        Assert.Empty(list);

        var read = CurrencyAccountList.Cleaned([null, new() { Account = "", Currency = "USD", Target = "1" }, new() { Account = "601/5", Currency = "usd", Target = "601/6" },
            new() { Account = "431", Currency = "USD", Target = "432" }, new() { Account = "431", Currency = "GBP", Target = "433" }]);
        Assert.Equal(["431 GBP 433", "431 USD 432", "601/5 USD 601/6"], read.Select(e => $"{e.Account} {e.Currency} {e.Target}"));
    }

    [Fact]
    public void The_choices_about_accounts_survive_a_restart_and_a_hand_edited_file()
    {
        string folder = Path.Combine(Path.GetTempPath(), "mic-" + Guid.NewGuid());
        string path = Path.Combine(folder, "settings.json");
        try
        {
            var file = new SettingsFile();
            file.General.TrimAccounts = true;
            file.General.CurrencyAccounts.Set("431", "USD", "432");
            new SettingsStore(path).Save(file);
            var loaded = new SettingsStore(path).Load().General;
            Assert.True(loaded.TrimAccounts);
            Assert.Equal("432", new ConverterOptions(loaded).CurrencyAccount("431", "usd"));

            File.WriteAllText(path, """
                { "version": 2, "general": { "currencyAccounts": [ null, { "account": " 431 ", "currency": "usd", "target": "432" },
                  { "account": "431", "currency": "USD", "target": "439" }, { "account": "", "currency": "USD", "target": "1" } ] } }
                """);
            loaded = new SettingsStore(path).Load().General;
            Assert.False(loaded.TrimAccounts);
            var only = Assert.Single(loaded.CurrencyAccounts);
            Assert.Equal(("431", "USD", "439"), (only.Account, only.Currency, only.Target));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    // ----- VIES -----

    [Fact]
    public void Vies_is_never_empty()
    {
        var purchase = Rows(new TestSheet(Layout.Purchases).Purchase(1d, "1", 100, 20, ("AH", "В брой"), ("AJ", "501")), new ConverterSettings());
        Assert.Equal(["1", "1"], purchase.Select(r => r.Cells[OperationsLayout.Vies]));

        var foreign = new TestSheet(Layout.Foreign).Invoice(1d, "1", 100, "EUR", 100).Process();
        Assert.Equal("1", OperationRows.Build(foreign, ConverterOptions.Default)[0].Cells[OperationsLayout.Vies]);

        var intraCommunity = Rows(new TestSheet(Layout.Sales).Sale(1d, "1", 470, 0, ("K", "702"), ("AF", 470d), ("AL", "В брой"), ("AN", "501")), new ConverterSettings());
        Assert.Equal(["2", "1"], intraCommunity.Select(r => r.Cells[OperationsLayout.Vies]));   // the payment is 1
    }

    [Fact]
    public void Vies_is_a_number_in_the_format_general_and_everything_else_is_text()
    {
        var rows = Rows(new TestSheet(Layout.Sales)
            .Sale(1d, "0000000001", 100, 0, ("AF", 100d), ("J", "DE123456789"))
            .Sale(1d, "0000000001", 50, 0, ("AI", 50d), ("K", "704"), ("J", "DE123456789"))   // 2;4
            .Sale(2d, "0000000002", 100, 20, ("AB", 100d), ("AC", 20d)), new ConverterSettings());
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".xls");
        try
        {
            DeltaWorkbook.Write(rows, path);   // reads it back and compares

            using var stream = File.OpenRead(path);
            using var book = new HSSFWorkbook(stream);
            var sheet = book.GetSheetAt(0);
            ICell Cell(int row, int column) => sheet.GetRow(row).GetCell(column);

            Assert.Equal(("VIES", "General", true), (Cell(0, OperationsLayout.Vies).StringCellValue,
                Cell(0, OperationsLayout.Vies).CellStyle.GetDataFormatString(), Cell(0, OperationsLayout.Vies).CellStyle.GetFont(book).IsBold));
            Assert.Equal((CellType.String, "2;4", "General"), (Cell(1, OperationsLayout.Vies).CellType,
                Cell(1, OperationsLayout.Vies).StringCellValue, Cell(1, OperationsLayout.Vies).CellStyle.GetDataFormatString()));
            Assert.Equal((CellType.Numeric, 1d, "General"), (Cell(2, OperationsLayout.Vies).CellType,
                Cell(2, OperationsLayout.Vies).NumericCellValue, Cell(2, OperationsLayout.Vies).CellStyle.GetDataFormatString()));

            foreach (int column in Enumerable.Range(0, OperationsLayout.Columns.Count).Where(c => c != OperationsLayout.Vies))
                Assert.Equal((CellType.String, "@"), (Cell(2, column).CellType, Cell(2, column).CellStyle.GetDataFormatString()));

            Assert.Equal(1d, WorkbookLoader.Load(path)[0].Cell(2, OperationsLayout.Vies));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void The_check_after_writing_tells_a_number_from_text()
    {
        var rows = Rows(new TestSheet(Layout.Purchases).Purchase(1d, "1", 100, 20), new ConverterSettings());
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".xls");
        try
        {
            DeltaWorkbook.Write(rows, path);
            rows[0].Cells[OperationsLayout.Vies] = "2";
            var problem = Assert.Throws<ConvertException>(() => DeltaWorkbook.Verify(rows, path));
            Assert.Contains("O2: „1“ вместо „2“", problem.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
