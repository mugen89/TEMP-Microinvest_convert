using System.Globalization;
using MicroinvestConvert.Core.Exchange;
using MicroinvestConvert.Core.Model;
using MicroinvestConvert.Core.Nomenclature;
using MicroinvestConvert.Core.Rules;
using MicroinvestConvert.Core.Settings;
using MicroinvestConvert.Core.Source;
using MicroinvestConvert.Core.Values;

namespace MicroinvestConvert.Core.Formats;

/// <summary>
/// Client_1: invoices, and credit notes, one row per document, the goods and the courier apart.
/// Recognised by the headers, read by the position of the columns. Its program writes the amounts
/// unrounded (12,345). By default each is rounded on its own, as the accountant did by hand
/// (<see cref="FormatSettings.RoundEachAmount"/>); otherwise they are taken as they are and
/// DocumentProcessor rounds the VAT and the total of each document once.
/// </summary>
public sealed class Client1Format : IClientFormat
{
    public const string FormatId = "Client_1";
    public const string Goods = "goods";
    public const string Courier = "courier";

    public string Id => FormatId;
    public OperationKind Kind => OperationKind.Sale;
    public string Description => "фактури и кредитни известия – по един ред за документ, стоките и куриерът поотделно (.xlsx)";

    public IReadOnlyList<FormatAmount> Amounts { get; } = [new(Goods, "Стоки"), new(Courier, "Куриерска услуга")];

    /// <summary>As the accountant imported the first file by hand.</summary>
    public FormatSettings Defaults() => new()
    {
        Name = FormatId,
        CounterAccount = "411",
        Accounts = new(StringComparer.OrdinalIgnoreCase) { [Goods] = "7021", [Courier] = "7031" },
        VatAccount = "4532",
        DealType = DealTypes.Internal,
        Reason = "Продажба на стоки и куриерска услуга",
        RoundEachAmount = true,
        VatLines = VatLines.PerDealType,
        Person = new PersonPartner { Name = "Население", Eik = "1111111111", VatNumber = "1111111111" },
        EikAsVatNumber = true,
    };

    // ----- the two files -----

    private sealed record Layout(
        string Part, int Order, string DocType, int Type, int Number, int Date, int OriginalNumber, int OriginalDate,
        int Partner, int Eik, int VatNumber, int GoodsBase, int GoodsVat, int CourierBase, int CourierVat, int Total,
        (int Column, string Words)[] Headers);

    private static readonly Layout Invoices = new("фактури", 0, DocumentTypes.Invoice,
        Type: 0, Number: 1, Date: 2, OriginalNumber: -1, OriginalDate: -1, Partner: 3, Eik: 4, VatNumber: 5,
        GoodsBase: 6, GoodsVat: 7, CourierBase: 9, CourierVat: 10, Total: 12,
        Headers: [(1, "invoice nr"), (2, "invoice date"), (6, "amount goods"), (7, "vat goods"), (9, "amount courier"), (10, "vat courier"), (12, "total")]);

    private static readonly Layout CreditNotes = new("кредитни известия", 1, DocumentTypes.CreditNote,
        Type: 0, Number: 1, Date: 2, OriginalNumber: 3, OriginalDate: 4, Partner: 5, Eik: 7, VatNumber: 6,
        GoodsBase: 8, GoodsVat: 9, CourierBase: 11, CourierVat: 12, Total: 14,
        Headers: [(1, "credit note number"), (2, "credit note date"), (3, "invoice number"), (8, "amount goods"), (9, "vat goods"),
            (11, "amount courier"), (12, "vat courier"), (14, "total")]);

    private static readonly Layout[] Layouts = [Invoices, CreditNotes];
    private const int SearchRows = 10;

    public FormatPart? Recognise(SheetData sheet)
    {
        for (int row = 0; row < Math.Min(SearchRows, sheet.Rows.Count); row++)
            foreach (var layout in Layouts)
                if (layout.Headers.All(h => Header(sheet, row, h.Column).Contains(h.Words, StringComparison.Ordinal)))
                    return new FormatPart(layout.Part, layout.Order, row);
        return null;
    }

    private static string Header(SheetData sheet, int row, int column) => CellValues.Text(sheet.Cell(row, column)).ToLowerInvariant();

    // ----- reading -----

    public void Read(SheetData sheet, FormatPart part, FormatSettings settings, OperationBatch batch)
    {
        var layout = Layouts.Single(l => l.Order == part.Order);
        for (int r = part.HeaderRow + 1; r < sheet.Rows.Count; r++)
        {
            if (CellValues.Norm(sheet.Cell(r, layout.Number)).Length == 0)
            {
                // The sum under the last row, and rows typed below it.
                string content = sheet.Rows[r].Select(CellValues.Norm).FirstOrDefault(t => t.Length > 0) ?? "";
                if (content.Length > 0) batch.SkippedRows.Add(new SkippedRow(r + 1, $"{layout.Part}: няма номер на документ (има „{content}“)"));
                continue;
            }

            batch.Documents.Add(ReadRow(sheet, r, layout, settings, batch.Documents.Count + 1));
        }
    }

    private OperationDocument ReadRow(SheetData sheet, int r, Layout layout, FormatSettings settings, int index)
    {
        string Text(int column) => CellValues.Norm(sheet.Cell(r, column));
        decimal Amount(int column) => CellValues.NumberOrZero(sheet.Cell(r, column));

        string type = Text(layout.Type);
        var date = CellValues.Date(sheet.Cell(r, layout.Date));
        string docType = TypeOf(type, layout.DocType);

        var doc = new OperationDocument
        {
            Kind = Kind,
            Index = index.ToString(CultureInfo.InvariantCulture),
            SourceDocType = type,
            PartnerId = string.Join(" / ", new[] { Text(layout.Eik), Text(layout.VatNumber) }.Where(t => t.Length > 0).Distinct()),
            DocType = docType,
            Date = date,
            Period = date is { } d ? new DateTime(d.Year, d.Month, 1) : null,
            Currency = Currencies.Euro,
            CounterAccount = settings.CounterAccount,
            Reason = DocumentTypes.IsCreditNote(docType) && settings.CreditNoteReason.Length > 0 ? settings.CreditNoteReason : settings.Reason,
        };
        doc.Number = DocumentNumbers.Read(sheet.Cell(r, layout.Number), doc);
        SetPartner(doc, Text(layout.Partner), Text(layout.Eik), Text(layout.VatNumber), settings);

        if (layout.OriginalNumber >= 0 && Text(layout.OriginalNumber) is { Length: > 0 } original)
        {
            var on = CellValues.Date(sheet.Cell(r, layout.OriginalDate));
            doc.Note = $"Към ф-ра № {original}" + (on is { } day ? $" от {day.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}" : "");
        }

        decimal total = Amount(layout.Total);
        AddAmount(doc, r, Amounts[0], Amount(layout.GoodsBase), Amount(layout.GoodsVat), total, settings);
        AddAmount(doc, r, Amounts[1], Amount(layout.CourierBase), Amount(layout.CourierVat), total, settings);
        if (doc.Lines.Count == 0) AddAmount(doc, r, Amounts[0], 0m, 0m, total, settings, evenZero: true);
        return doc;
    }

    // The words of column A, then the file the row is in.
    private static string TypeOf(string text, string ofFile)
    {
        string s = text.ToLowerInvariant();
        if (s.Contains("credit")) return DocumentTypes.CreditNote;
        if (s.Contains("debit")) return DocumentTypes.DebitNote;
        if (s.Contains("invoice")) return DocumentTypes.Invoice;
        return DocumentTypes.Find(text)?.ShortName ?? ofFile;
    }

    // A person has no ЕИК: nothing, nines, ones („1111111111" stands for „Население"), or only the word.
    private static void SetPartner(OperationDocument doc, string name, string eikCell, string vatCell, FormatSettings settings)
    {
        var person = settings.Person;
        var byEik = PartnerIdentity.Parse(eikCell);
        var byVat = PartnerIdentity.Parse(vatCell);
        string eik = byEik.Eik.Length > 0 ? byEik.Eik : byVat.Eik;
        string vat = byVat.VatNumber.Length > 0 ? byVat.VatNumber : byEik.VatNumber;

        bool isPerson = (eik.Length == 0 && vat.Length == 0) ||
                        (eik.Length > 0 && eik.All(c => c == eik[0]) && vat.Length == 0) ||
                        name.Equals("Физическо лице", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("Население", StringComparison.OrdinalIgnoreCase);
        if (isPerson)
        {
            doc.PartnerName = person.Name.Length > 0 ? person.Name : name;
            doc.Eik = person.Eik;
            doc.VatNumber = person.VatNumber;
            return;
        }

        doc.PartnerName = name;
        doc.Eik = eik;
        doc.VatNumber = vat.Length == 0 && settings.EikAsVatNumber ? eik : vat;
    }

    private void AddAmount(OperationDocument doc, int r, FormatAmount amount, decimal @base, decimal vat, decimal total,
        FormatSettings settings, bool evenZero = false)
    {
        if (@base == 0m && vat == 0m && !evenZero) return;
        if (settings.RoundEachAmount)
        {
            @base = DocumentProcessor.Cents(@base);
            vat = DocumentProcessor.Cents(vat);
        }

        doc.Lines.Add(new LedgerLine
        {
            SourceRow = r + 1,
            Bucket = Kind == OperationKind.Sale ? LedgerBucket.Sale20 : LedgerBucket.PurchaseFullCredit,
            Account = settings.AccountOf(amount),
            AccountName = amount.Title,
            Base = @base,
            Vat = vat,
            SellerTotal = doc.Lines.Count == 0 ? total : 0m,
            PresetDealType = settings.PresetDealType,
        });
    }
}
