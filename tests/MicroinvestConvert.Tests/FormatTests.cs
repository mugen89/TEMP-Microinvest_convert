using MicroinvestConvert.Core.Exchange;
using MicroinvestConvert.Core.Formats;
using MicroinvestConvert.Core.Model;
using MicroinvestConvert.Core.Nomenclature;
using MicroinvestConvert.Core.Output;
using MicroinvestConvert.Core.Rules;
using MicroinvestConvert.Core.Settings;
using MicroinvestConvert.Core.Source;
using static MicroinvestConvert.Tests.TestSheet;

namespace MicroinvestConvert.Tests;

/// <summary>„Други формати“: the files of a client's own program, read with a setup made for them.</summary>
public sealed class FormatTests
{
    private static readonly Client1Format Format = new();

    private static OperationBatch Read(Client1Sheet sheet, FormatSettings? settings = null) =>
        FormatReader.Read(Format, [("фактури.xlsx", [sheet.ToSheet()])], settings ?? Format.Defaults());

    private static OperationBatch Process(OperationBatch batch, FormatSettings? settings = null, ConverterSettings? general = null)
    {
        new DocumentProcessor(new ConverterOptions(general ?? new ConverterSettings(), null, settings ?? Format.Defaults())).Process(batch);
        return batch;
    }

    private static FormatSettings With(Action<FormatSettings> change)
    {
        var settings = Format.Defaults();
        change(settings);
        return settings;
    }

    // ----- recognising -----

    [Fact]
    public void Both_files_of_Client_1_are_recognised_by_their_headers_and_nothing_else_is()
    {
        Assert.Equal(new FormatPart("фактури", 0, 0), Format.Recognise(new Client1Sheet().ToSheet()));
        Assert.Equal(new FormatPart("кредитни известия", 1, 2), Format.Recognise(new Client1Sheet(creditNotes: true, rowsAbove: 2).ToSheet()));

        Assert.Null(ClientFormats.Detect([new TestSheet(Layout.Sales).ToSheet()]));
        Assert.Null(ClientFormats.Detect([new Client1Sheet(rowsAbove: 10).ToSheet()]));   // the headers are looked for in the first ten rows
        Assert.Same(ClientFormats.Find(Client1Format.FormatId),
            ClientFormats.Detect([new TestSheet(Layout.Sales).ToSheet(), new Client1Sheet().ToSheet()]));   // another sheet before it
    }

    [Fact]
    public void A_file_of_another_kind_is_refused_with_what_is_expected()
    {
        var error = Assert.Throws<ConvertException>(() => FormatReader.Read(Format,
            [("фактури.xlsx", [new Client1Sheet().Invoice("1", "Тест ООД", SupplierEik, SupplierVat, 10, 2).ToSheet()]),
             ("продажби.xlsx", [new TestSheet(Layout.Sales).ToSheet()])], Format.Defaults()));
        Assert.StartsWith("„продажби.xlsx“ не е файл на формата „Client_1“.", error.Message);
        Assert.Contains(Format.Description, error.Message);

        Assert.Throws<ConvertException>(() => Read(new Client1Sheet()));   // headers only
    }

    // ----- reading -----

    [Fact]
    public void An_invoice_has_a_line_for_the_goods_and_one_for_the_courier()
    {
        var batch = Read(new Client1Sheet().Invoice(12345d, "Тест ООД", SupplierEik, SupplierVat, 100, 20, 5, 1));
        var doc = Assert.Single(batch.Documents);

        Assert.Equal((DocumentTypes.Invoice, "0000012345", "Тест ООД", SupplierEik, SupplierVat),
            (doc.DocType, doc.Number, doc.PartnerName, doc.Eik, doc.VatNumber));
        Assert.Equal((Client1Sheet.Day, new DateTime(2026, 10, 1), Currencies.Euro), (doc.Date!.Value, doc.Period!.Value, doc.Currency));
        Assert.Equal(("411", "Продажба на стоки и куриерска услуга", "1"), (doc.CounterAccount, doc.Reason, doc.Index));
        Assert.Equal([("7021", 100m, 20m), ("7031", 5m, 1m)], doc.Lines.Select(l => (l.Account, l.Base, l.Vat)));

        Process(batch);
        Assert.Equal("7021;7031;4532", doc.Accounts());   // the VAT once, as in the manual import
        Assert.Equal("100;5;21", doc.Amounts());
        Assert.Equal("1;1;1", doc.Deals());               // from the settings, not from the rules
        Assert.All(doc.Lines, l => Assert.Equal(SaleRules.PresetWhy, l.Why));
        Assert.False(doc.Has(IssueCode.VatAtZeroDeal));   // the deal type was chosen for it
        Assert.True(doc.WillExport);
    }

    [Fact]
    public void Without_a_courier_there_is_one_line_and_without_amounts_a_line_of_zero()
    {
        var batch = Read(new Client1Sheet()
            .Invoice("1", "Тест ООД", SupplierEik, SupplierVat, 50, 10)
            .Invoice("2", "Тест ООД", SupplierEik, SupplierVat, 0, 0));
        Assert.Equal(["7021"], batch.Documents[0].Lines.Select(l => l.Account));
        Assert.Equal([("7021", 0m, 0m)], batch.Documents[1].Lines.Select(l => (l.Account, l.Base, l.Vat)));
    }

    [Fact]
    public void The_deal_type_of_the_rules_is_used_when_the_settings_leave_it_to_them()
    {
        var settings = With(s => s.DealType = 0);
        var doc = Process(Read(new Client1Sheet().Invoice("1", "Тест ООД", SupplierEik, SupplierVat, 100, 20, 5, 1), settings), settings)
            .Documents.Single();
        Assert.Equal("7;7;7", doc.Deals());
        Assert.All(doc.Lines, l => Assert.NotEqual(SaleRules.PresetWhy, l.Why));
    }

    [Theory]
    [InlineData(true, "16.38;3.28")]    // each amount on its own, as the accountant rounded by hand
    [InlineData(false, "16.37;3.28")]   // the VAT once, the base to the total of the file
    public void Amounts_of_the_file_are_rounded_as_the_settings_say(bool eachAmount, string amounts)
    {
        var settings = With(s => s.RoundEachAmount = eachAmount);
        var doc = Process(Read(new Client1Sheet().Invoice("1", "Тест ООД", SupplierEik, SupplierVat, 16.375, 3.275, total: 19.65), settings), settings)
            .Documents.Single();
        Assert.Equal(amounts, doc.Amounts());
    }

    [Fact]
    public void A_person_is_written_as_the_settings_say_and_a_company_without_a_VAT_number_by_its_EIK()
    {
        var batch = Read(new Client1Sheet()
            .Invoice("1", "Иван Петров", "", "", 10, 2)                     // no ЕИК
            .Invoice("2", "Мария Георгиева", "999999999", "", 10, 2)        // one digit again and again
            .Invoice("3", "Физическо лице", SupplierEik, "", 10, 2)         // the word
            .Invoice("4", "Тест ООД", SupplierEik, "", 10, 2)               // a company without a VAT number
            .Invoice("5", "Тест ООД", SupplierEik, SupplierVat, 10, 2));

        Assert.Equal(
        [
            ("Население", "1111111111", "1111111111"),
            ("Население", "1111111111", "1111111111"),
            ("Население", "1111111111", "1111111111"),
            ("Тест ООД", SupplierEik, SupplierEik),
            ("Тест ООД", SupplierEik, SupplierVat),
        ], batch.Documents.Select(d => (d.PartnerName, d.Eik, d.VatNumber)));

        var settings = With(s =>
        {
            s.Person = new PersonPartner { Eik = "999999999999" };
            s.EikAsVatNumber = false;
        });
        batch = Read(new Client1Sheet().Invoice("1", "Иван Петров", "", "", 10, 2).Invoice("2", "Тест ООД", SupplierEik, "", 10, 2), settings);
        Assert.Equal([("Иван Петров", "999999999999", ""), ("Тест ООД", SupplierEik, "")],
            batch.Documents.Select(d => (d.PartnerName, d.Eik, d.VatNumber)));
    }

    [Fact]
    public void A_credit_note_says_which_invoice_it_corrects_and_keeps_its_signs()
    {
        var sheet = new Client1Sheet(creditNotes: true).CreditNote(777d, 12345d, "Тест ООД", SupplierEik, SupplierVat, -10, -2);
        var doc = Process(Read(sheet)).Documents.Single();

        Assert.Equal((DocumentTypes.CreditNote, "0000000777", "Към ф-ра № 12345 от 05.10.2026"), (doc.DocType, doc.Number, doc.Note));
        Assert.Equal(("Продажба на стоки и куриерска услуга", SupplierEik, SupplierVat), (doc.Reason, doc.Eik, doc.VatNumber));
        Assert.Equal("-10;-2", doc.Amounts());

        var settings = With(s => s.CreditNoteReason = "Връщане на стока");
        Assert.Equal("Връщане на стока", Read(sheet, settings).Documents.Single().Reason);
    }

    [Fact]
    public void The_sum_under_the_last_row_is_skipped_and_said()
    {
        var batch = Read(new Client1Sheet()
            .Invoice("1", "Тест ООД", SupplierEik, SupplierVat, 10, 2)
            .Invoice("2", "Тест ООД", SupplierEik, SupplierVat, 20, 4)
            .Raw(null, null, null, null, null, null, 30d, 6d, 36d, 0d, 0d, 0d, 36d)
            .Raw(null, null, null, null, null, null, null, null, null, null, null, null, null));

        Assert.Equal(2, batch.Documents.Count);
        var skipped = Assert.Single(batch.SkippedRows);
        Assert.Equal(4, skipped.Row);
        Assert.Contains("няма номер на документ", skipped.Reason);
    }

    [Fact]
    public void Several_files_are_one_batch_with_the_invoices_first()
    {
        var invoices = new Client1Sheet().Invoice("1", "Тест ООД", SupplierEik, SupplierVat, 10, 2).Invoice("2", "Тест ООД", SupplierEik, SupplierVat, 20, 4);
        var credits = new Client1Sheet(creditNotes: true).CreditNote("3", "1", "Тест ООД", SupplierEik, SupplierVat, -10, -2);
        var batch = FormatReader.Read(Format,
            [(@"C:\a\кредитни.xlsx", [credits.ToSheet()]), (@"C:\a\фактури.xlsx", [new TestSheet(Layout.Sales).ToSheet(), invoices.ToSheet("Фактури")])],
            Format.Defaults());

        Assert.Equal([@"C:\a\фактури.xlsx", @"C:\a\кредитни.xlsx"], batch.Sources);
        Assert.Equal("фактури.xlsx + кредитни.xlsx", batch.SourceNames);
        Assert.Equal(("Client_1 · фактури + кредитни известия", "Client_1", "Client_1", "Фактури, Sheet1"),
            (batch.LayoutName, batch.ClientName, batch.FormatId, batch.SheetName));
        Assert.Equal([(DocumentTypes.Invoice, "1"), (DocumentTypes.Invoice, "2"), (DocumentTypes.CreditNote, "3")],
            batch.Documents.Select(d => (d.DocType, d.Index)));
        Assert.Equal(OperationKind.Sale, batch.Kind);
    }

    [Fact]
    public void The_name_of_the_setup_is_the_name_of_the_batch()
    {
        var settings = With(s => s.Name = "Магазин 1");
        var batch = Read(new Client1Sheet().Invoice("1", "Тест ООД", SupplierEik, SupplierVat, 10, 2), settings);
        Assert.Equal(("Магазин 1", "Магазин 1 · фактури"), (batch.ClientName, batch.LayoutName));
        Assert.Equal("Магазин 1", ClientFormats.Title(Format, settings));
        Assert.Equal("Client_1", ClientFormats.Title(Format, With(s => s.Name = "")));
    }

    // ----- the accounts -----

    [Fact]
    public void The_accounts_and_the_VAT_come_from_the_settings_of_the_format()
    {
        var settings = With(s =>
        {
            s.CounterAccount = "411/5";
            s.Accounts[Client1Format.Goods] = "702/1";
            s.VatAccount = "4539";
            s.VatLines = VatLines.PerAccount;
        });
        var batch = Process(Read(new Client1Sheet().Invoice("1", "Тест ООД", SupplierEik, SupplierVat, 100, 20, 5, 1), settings), settings);
        var row = OperationRows.Build(batch, new ConverterOptions(new ConverterSettings(), null, settings)).Single();

        Assert.Equal("411/5-702/1;4539;7031;4539", row.Cells[IndexOf("B")]);
        Assert.Equal("100;20;5;1", row.Cells[IndexOf("A")]);
    }

    [Fact]
    public void Without_a_VAT_account_of_its_own_the_format_takes_the_general_one()
    {
        var settings = With(s =>
        {
            s.VatAccount = "";
            s.VatLines = null;
        });
        var general = new ConverterSettings { SaleVatAccount = "4532/9", VatLines = VatLines.PerAccount };
        var doc = Process(Read(new Client1Sheet().Invoice("1", "Тест ООД", SupplierEik, SupplierVat, 100, 20, 5, 1), settings), settings, general)
            .Documents.Single();
        Assert.Equal("7021;4532/9;7031;4532/9", doc.Accounts());
    }

    [Fact]
    public void A_row_of_the_output_cell_by_cell()
    {
        var batch = Process(Read(new Client1Sheet().Invoice(12345d, "Тест ООД", SupplierEik, SupplierVat, 100, 20, 5, 1)));
        var row = OperationRows.Build(batch, new ConverterOptions(new ConverterSettings(), null, Format.Defaults())).Single();

        Assert.Equal(["100;5;21", "411-7021;7031;4532", "2026-10-05", "Тест ООД", SupplierEik, SupplierVat, "", "0000012345",
            DocumentTypes.Invoice, "2026-10-05", "Продажба на стоки и куриерска услуга"], row.Cells[..11]);
        Assert.Equal("1;1;1", row.Cells[IndexOf("N")]);
    }

    // ----- the settings, kept as text -----

    [Fact]
    public void The_settings_come_back_as_they_were_written()
    {
        var settings = With(s =>
        {
            s.Name = "Магазин 1";
            s.Accounts[Client1Format.Courier] = "709";
            s.DealType = DealTypes.Sale20;
            s.VatLines = VatLines.PerAccount;
            s.RoundEachAmount = false;
            s.Person.Name = "";
        });
        var read = FormatSettings.FromJson(settings.ToJson(), Format.Defaults());
        Assert.Equal(settings.ToJson(), read.ToJson());
        Assert.Equal((7, "709", "7021"), (read.PresetDealType!.Value, read.AccountOf(Format.Amounts[1]), read.AccountOf(Format.Amounts[0])));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{ не е JSON")]
    public void Nothing_or_a_damaged_value_gives_the_defaults(string? json) =>
        Assert.Equal(Format.Defaults().ToJson(), FormatSettings.FromJson(json, Format.Defaults()).ToJson());

    [Fact]
    public void An_older_or_edited_value_is_repaired()
    {
        var read = FormatSettings.FromJson("""
            { "name": " Магазин ", "counterAccount": "411 / 1", "accounts": { "goods": "702" }, "dealType": 99,
              "vatLines": "Nothing", "person": null, "unknown": 1 }
            """, Format.Defaults());

        Assert.Equal(("Магазин", "411/1", "702", "7031"), (read.Name, read.CounterAccount, read.AccountOf(Format.Amounts[0]), read.AccountOf(Format.Amounts[1])));
        Assert.Equal((DealTypes.Internal, (VatLines?)VatLines.PerDealType), (read.DealType, read.VatLines));
        Assert.Equal("", read.Person.Name);
    }

    // ----- undo -----

    [Fact]
    public void A_document_comes_back_whole_from_what_was_kept_of_it()
    {
        var batch = Process(Read(new Client1Sheet().Invoice("1", "Тест ООД", SupplierEik, SupplierVat, 100, 20, 5, 1)));
        var doc = batch.Documents[0];
        var before = Enum.GetValues<DocField>().Select(doc.GetText).ToList();
        var lines = doc.Lines.ToList();
        var state = doc.Capture();

        Assert.True(doc.TrySet(DocField.Number, "0000000099", out _));
        Assert.True(doc.TrySet(DocField.AccountingDate, "31.10.2026", out _));
        Assert.True(doc.Lines[0].TrySet(LineField.Account, "703", out _));
        Assert.True(doc.Lines[1].TrySet(LineField.DealType, "7", out _));
        doc.Export = false;
        doc.Lines.RemoveAt(1);

        doc.Restore(state);
        Assert.Equal(before, Enum.GetValues<DocField>().Select(doc.GetText));
        Assert.Equal(lines, doc.Lines);
        Assert.Equal(("7021", "", true), (doc.Lines[0].Account, doc.Lines[1].GetText(LineField.DealType), doc.Export));
        Assert.Null(doc.AccountingDateOverride);
    }
}
