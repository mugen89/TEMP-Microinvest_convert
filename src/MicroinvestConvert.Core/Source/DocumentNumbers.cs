using MicroinvestConvert.Core.Model;
using MicroinvestConvert.Core.Nomenclature;
using MicroinvestConvert.Core.Values;

namespace MicroinvestConvert.Core.Source;

/// <summary>The number of a document, as every reader takes it from its cell.</summary>
internal static class DocumentNumbers
{
    /// <summary>
    /// Excel drops the leading zeros of a number typed as a number: 1234 was 0000001234. The type
    /// of the document has to be known already.
    /// </summary>
    public static string Read(object? cell, OperationDocument doc)
    {
        string number = CellValues.Norm(cell);
        if (!CellValues.IsNumeric(cell) || number.Length is 0 or >= 10 || !number.All(char.IsAsciiDigit)) return number;
        if (doc.DocType is not (DocumentTypes.Invoice or DocumentTypes.DebitNote or DocumentTypes.CreditNote)) return number;

        string padded = number.PadLeft(10, '0');
        doc.ReadIssues.Add(new Issue(IssueCode.PaddedNumber,
            $"Номерът в клетката е число ({number}) – допълнен е до 10 знака: {padded}."));
        return padded;
    }
}
