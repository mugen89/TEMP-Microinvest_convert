using MicroinvestConvert.Core.Source;

namespace MicroinvestConvert.Tests;

/// <summary>
/// The two files of the setup Client_1 – invoices, credit notes – built in memory. The headers
/// carry only the words the format looks for; every name, number and amount is invented.
/// </summary>
internal sealed class Client1Sheet
{
    public static readonly DateTime Day = new(2026, 10, 5);

    private readonly List<object?[]> _rows = [];

    public Client1Sheet(bool creditNotes = false, int rowsAbove = 0)
    {
        for (int i = 0; i < rowsAbove; i++) _rows.Add(new object?[15]);
        _rows.Add(creditNotes
            ? ["Type", "Credit note number", "Credit note date", "Invoice number", "Invoice date", "Customer", "VAT ID", "Company ID",
                "Amount goods", "VAT goods", "Goods with VAT", "Amount courier", "VAT courier", "Courier with VAT", "Total"]
            : ["Type", "Invoice Nr", "Invoice Date", "Customer", "Company ID", "VAT ID", "Amount goods", "VAT goods", "Goods with VAT",
                "Amount courier", "VAT courier", "Courier with VAT", "Total", null, null]);
    }

    public Client1Sheet Invoice(object number, string customer, string eik, string vat, double goods, double goodsVat,
        double courier = 0, double courierVat = 0, DateTime? date = null, double? total = null)
    {
        _rows.Add(["Invoice", number, date ?? Day, customer, eik, vat, goods, goodsVat, goods + goodsVat,
            courier, courierVat, courier + courierVat, total ?? goods + goodsVat + courier + courierVat, null, null]);
        return this;
    }

    public Client1Sheet CreditNote(object number, object invoice, string customer, string eik, string vat, double goods, double goodsVat,
        double courier = 0, double courierVat = 0, DateTime? date = null)
    {
        _rows.Add(["Credit note", number, date ?? Day.AddDays(10), invoice, Day, customer, vat, eik, goods, goodsVat, goods + goodsVat,
            courier, courierVat, courier + courierVat, goods + goodsVat + courier + courierVat]);
        return this;
    }

    /// <summary>A row as it is: the sum under the last document, a word typed below.</summary>
    public Client1Sheet Raw(params object?[] cells)
    {
        _rows.Add(cells);
        return this;
    }

    public SheetData ToSheet(string name = "Sheet1") => new(name, _rows);

    /// <summary>The same as a workbook on the disk; returns its path.</summary>
    public string Save(string folder, string name)
    {
        using var book = new NPOI.HSSF.UserModel.HSSFWorkbook();
        var page = book.CreateSheet("Sheet1");
        var date = book.CreateCellStyle();
        date.DataFormat = book.CreateDataFormat().GetFormat("dd.mm.yyyy");
        for (int r = 0; r < _rows.Count; r++)
        {
            var row = page.CreateRow(r);
            for (int c = 0; c < _rows[r].Length; c++)
                switch (_rows[r][c])
                {
                    case null: break;
                    case double number: row.CreateCell(c).SetCellValue(number); break;
                    case DateTime day:
                        var cell = row.CreateCell(c);
                        cell.SetCellValue(day);
                        cell.CellStyle = date;
                        break;
                    case var text: row.CreateCell(c).SetCellValue(text.ToString()); break;
                }
        }

        string path = Path.Combine(folder, name);
        using var file = File.Create(path);
        book.Write(file, true);
        return path;
    }
}
