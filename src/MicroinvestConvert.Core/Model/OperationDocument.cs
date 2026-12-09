using System.Globalization;
using MicroinvestConvert.Core.Exchange;
using MicroinvestConvert.Core.Nomenclature;
using MicroinvestConvert.Core.Values;

namespace MicroinvestConvert.Core.Model;

/// <summary>The fields of a document the user can correct.</summary>
public enum DocField
{
    DocType,
    Number,
    Date,
    Period,
    AccountingDate,
    PartnerName,
    Eik,
    VatNumber,
    Currency,
    RateDate,
    Rate,
    Payment,
    CounterAccount,
    CashAccount,
    Reason,
    CashReason,
    Note,
    Note2,
    Vies,
}

/// <summary>One document of the file — one row of „Операции" (two when it is paid in cash).</summary>
public sealed class OperationDocument
{
    // ----- identity -----

    public required OperationKind Kind { get; init; }

    /// <summary>„№" of the file (column A).</summary>
    public string Index { get; init; } = "";
    public string SourceDocType { get; init; } = "";
    public int? SourceDocCode { get; init; }

    /// <summary>„ЕИК / ДДС номер" exactly as in the file.</summary>
    public string PartnerId { get; init; } = "";

    // ----- editable -----

    public string DocType { get; set; } = "";
    public string Number { get; set; } = "";
    public DateTime? Date { get; set; }

    /// <summary>First day of the tax period.</summary>
    public DateTime? Period { get; set; }

    /// <summary>Set by hand; null = by the rule.</summary>
    public DateTime? AccountingDateOverride { get; set; }
    public string PartnerName { get; set; } = "";
    public string Eik { get; set; } = "";
    public string VatNumber { get; set; } = "";

    /// <summary>The currency of the amounts. Set by hand it stands for every row.</summary>
    public string Currency { get; set; } = "";

    /// <summary>The day whose exchange rate is used; null = the date of the document.</summary>
    public DateTime? RateDateOverride { get; set; }

    /// <summary>Units of the currency for one euro, typed in; null = the official rate.</summary>
    public decimal? RateOverride { get; set; }
    public PaymentMethod Payment { get; set; }

    private string _counterAccount = "", _cashAccount = "";

    /// <summary>401 / 411 as in the file.</summary>
    public string CounterAccount { get => _counterAccount; set => _counterAccount = AccountText.Normalise(value); }
    public string CashAccount { get => _cashAccount; set => _cashAccount = AccountText.Normalise(value); }
    public string Reason { get; set; } = "";
    public string CashReason { get; set; } = "";
    public string Note { get; set; } = "";
    public string Note2 { get; set; } = "";

    /// <summary>VIES set by hand; null = by the deal type. Sales only.</summary>
    public int? ViesOverride { get; set; }

    /// <summary>Unticked by the user = not written.</summary>
    public bool Export { get; set; } = true;

    public List<LedgerLine> Lines { get; } = [];

    /// <summary>Remarks made while reading the row (kept through every recalculation).</summary>
    public List<Issue> ReadIssues { get; } = [];

    // ----- calculated by DocumentProcessor -----

    /// <summary>Column C, and column P.</summary>
    public DateTime? AccountingDate { get; internal set; }

    /// <summary>How the amounts in other currencies became euro, one for every currency.</summary>
    public IReadOnlyList<Conversion> Conversions { get; internal set; } = [];

    /// <summary>A day whose rates have not been downloaded, and are needed to convert or to compare with.</summary>
    public DateTime? UnknownRateDay { get; internal set; }

    /// <summary>The amounts and accounts of columns A and B, in their order.</summary>
    public IReadOnlyList<EntrySegment> Segments { get; internal set; } = [];
    public IReadOnlyList<VatGroup> VatGroups { get; internal set; } = [];
    public List<Issue> Issues { get; } = [];

    /// <summary>The accounts as they go into the file.</summary>
    public string CounterAccountOut { get; internal set; } = "";
    public string CashAccountOut { get; internal set; } = "";

    /// <summary>The currency the amounts on those accounts are written with; empty = euro only.</summary>
    public string CounterCurrency { get; internal set; } = "";
    public string CashCurrency { get; internal set; } = "";

    /// <summary>In euro.</summary>
    public decimal TotalBase { get; internal set; }
    public decimal TotalVat { get; internal set; }
    public decimal TotalGross { get; internal set; }

    /// <summary>The whole document in its currency; null when it is in euro, or in several.</summary>
    public decimal? TotalInCurrency { get; internal set; }

    /// <summary>Left out because of the „без дневник" setting.</summary>
    public bool SkippedBySetting { get; internal set; }

    public bool HasErrors => Issues.Any(i => i.Severity == IssueSeverity.Error);

    /// <summary>A warning nobody has ticked off yet.</summary>
    public bool HasWarnings => Issues.Any(i => i.Severity == IssueSeverity.Warning && !i.Reviewed);

    /// <summary>The document goes into the file.</summary>
    public bool WillExport => Export && !SkippedBySetting && !HasErrors;

    public bool IsCash => Payment == PaymentMethod.Cash;

    /// <summary>The currency of the amounts of a row.</summary>
    public string CurrencyOf(LedgerLine line) =>
        (IsEdited(DocField.Currency) || line.Currency.Length == 0 ? Currency : line.Currency) is { Length: > 0 } code ? code : Currencies.Euro;

    /// <summary>The currencies of the rows that are not in euro, in their order.</summary>
    public IReadOnlyList<string> ForeignCurrencies => Lines.Select(CurrencyOf).Where(c => c != Currencies.Euro).Distinct().ToList();

    /// <summary>The currency of every row; empty when they are in euro, or not all in the same one.</summary>
    public string OnlyCurrency => Lines.Select(CurrencyOf).Distinct().ToList() is [var one] && one != Currencies.Euro ? one : "";

    /// <summary>
    /// The currency of the whole document – the accounts of the partner and of the payment are in it:
    /// the one of every row, the euro included; empty when the rows are in several.
    /// </summary>
    public string DocumentCurrency => Lines.Select(CurrencyOf).Distinct().ToList() switch
    {
        [var one] => one,
        [] => Currency.Length > 0 ? Currency : Currencies.Euro,
        _ => "",
    };

    /// <summary>Some amount has to become euro.</summary>
    public bool InForeignCurrency => Lines.Exists(l => CurrencyOf(l) != Currencies.Euro);

    /// <summary>Every amount is in euro: it was, or it has been converted.</summary>
    public bool IsInEuro => ForeignCurrencies.All(c => Conversions.Any(x => x.Currency == c));

    /// <summary>The day of the exchange rate.</summary>
    public DateTime? RateDate => RateDateOverride ?? Date;

    /// <summary>The conversion of a row; null when it is in euro, or nothing is known.</summary>
    public Conversion? ConversionOf(LedgerLine line)
    {
        string currency = CurrencyOf(line);
        return Conversions.FirstOrDefault(c => c.Currency == currency);
    }

    /// <summary>The distinct deal types of the document, in the order of its amounts.</summary>
    public IEnumerable<int> DealTypesUsed => Segments.Select(s => s.DealType).Distinct();

    public string Title => (Number.Length > 0 ? Number : "№ " + Index) + (PartnerName.Length > 0 ? " · " + PartnerName : "");

    // ----- ticked off -----

    // With its message: when the finding changes, it has to be looked at again.
    private readonly HashSet<(IssueCode Code, string Message)> _reviewed = [];

    internal bool IsReviewed(Issue issue) => _reviewed.Contains((issue.Code, issue.Message));

    /// <summary>The user looked at a warning and it is fine. Shows after the next processing.</summary>
    public void SetReviewed(Issue issue, bool reviewed)
    {
        if (reviewed) _reviewed.Add((issue.Code, issue.Message));
        else _reviewed.Remove((issue.Code, issue.Message));
    }

    // ----- editing -----

    private readonly Dictionary<DocField, string> _original = [];
    private List<LedgerLine> _originalLines = [];

    internal void RememberOriginal()
    {
        foreach (var field in Enum.GetValues<DocField>()) _original[field] = GetText(field);
        foreach (var line in Lines) line.RememberOriginal();
        _originalLines = [.. Lines];
    }

    public bool IsEdited(DocField field) => _original.TryGetValue(field, out var was) && was != GetText(field);

    public bool AnyEdited =>
        Enum.GetValues<DocField>().Any(IsEdited) || Lines.Any(l => l.AnyEdited) || Lines.Count != _originalLines.Count;

    /// <summary>Back to what the file said.</summary>
    public void Revert()
    {
        foreach (var (field, was) in _original) TrySet(field, was, out _);
        RevertLines();
        _reviewed.Clear();
        Export = true;
    }

    /// <summary>The amounts, accounts and deal types as the file had them; the rest stays.</summary>
    public void RevertLines()
    {
        Lines.Clear();
        Lines.AddRange(_originalLines);
        foreach (var line in Lines) line.Revert();
    }

    /// <summary>Everything the user can change, as it is now – to be put back by <see cref="Restore"/> („Отмени“).</summary>
    public DocumentState Capture() => new(
        Enum.GetValues<DocField>().ToDictionary(f => f, GetText),
        Export,
        [.. Lines.Select(l => (l, l.Capture()))]);

    /// <summary>Back to what <see cref="Capture"/> kept: the fields, the lines (also a split one) and „записва се“.</summary>
    public void Restore(DocumentState state)
    {
        Lines.Clear();
        foreach (var (line, values) in state.Lines)
        {
            line.Restore(values);
            Lines.Add(line);
        }

        foreach (var (field, text) in state.Fields) TrySet(field, text, out _);
        Export = state.Export;
    }

    /// <summary>
    /// Splits a line whose VAT belongs to a part of its base only: the part the VAT is
    /// <paramref name="rate"/> percent of, and the rest without VAT. Null when there is no such split.
    /// </summary>
    public static (decimal Taxed, decimal Untaxed)? SplitOf(LedgerLine line, decimal rate)
    {
        if (line.Vat == 0m || rate <= 0m) return null;
        decimal taxed = Math.Round(line.Vat * 100m / rate, 2, MidpointRounding.AwayFromZero);
        decimal rest = line.Base - taxed;
        return rest != 0m && Math.Sign(rest) == Math.Sign(line.Base) && Math.Sign(taxed) == Math.Sign(line.Base)
            ? (taxed, rest)
            : null;
    }

    /// <summary>Does the split of <see cref="SplitOf"/>; the two parts get the given deal types.</summary>
    public bool Split(LedgerLine line, decimal rate, int taxedDeal, int restDeal)
    {
        int at = Lines.IndexOf(line);
        if (at < 0 || SplitOf(line, rate) is not { } split) return false;

        Lines[at] = line.Part(split.Taxed, line.Vat, rate, taxedDeal, line.SellerTotal);
        Lines.Insert(at + 1, line.Part(split.Untaxed, 0m, 0m, restDeal, 0m));
        return true;
    }

    private const string DateFormat = "dd.MM.yyyy";
    private const string PeriodFormat = "MM.yyyy";

    public string GetText(DocField field) => field switch
    {
        DocField.DocType => DocType,
        DocField.Number => Number,
        DocField.Date => Date?.ToString(DateFormat, CultureInfo.InvariantCulture) ?? "",
        DocField.Period => Period?.ToString(PeriodFormat, CultureInfo.InvariantCulture) ?? "",
        DocField.AccountingDate => AccountingDateOverride?.ToString(DateFormat, CultureInfo.InvariantCulture) ?? "",
        DocField.PartnerName => PartnerName,
        DocField.Eik => Eik,
        DocField.VatNumber => VatNumber,
        DocField.Currency => Currency,
        DocField.RateDate => RateDateOverride?.ToString(DateFormat, CultureInfo.InvariantCulture) ?? "",
        DocField.Rate => RateOverride?.ToString("0.##########", CultureInfo.InvariantCulture) ?? "",
        DocField.Payment => PaymentMethods.Label(Payment),
        DocField.CounterAccount => CounterAccount,
        DocField.CashAccount => CashAccount,
        DocField.Reason => Reason,
        DocField.CashReason => CashReason,
        DocField.Note => Note,
        DocField.Note2 => Note2,
        DocField.Vies => ViesOverride?.ToString(CultureInfo.InvariantCulture) ?? "",
        _ => "",
    };

    /// <summary>Sets a field from typed or pasted text. False with a reason when the text makes no sense.</summary>
    public bool TrySet(DocField field, string? text, out string error)
    {
        error = "";
        string value = CellValues.Clean(text);

        switch (field)
        {
            case DocField.DocType:
                // „Ф-ра", „Фактура" or „Ф-ра – Фактура"
                var type = DocumentTypes.Find(value) ?? DocumentTypes.All.FirstOrDefault(t => t.Label == value);
                if (type == null && value.Length > 0)
                {
                    error = $"„{value}“ не е тип документ от номенклатурата на Делта Pro.";
                    return false;
                }

                DocType = type?.ShortName ?? "";
                return true;

            case DocField.Number:
                Number = value;
                return true;

            case DocField.Date:
                return SetDate(value, d => Date = d, out error);

            case DocField.AccountingDate:
                return SetDate(value, d => AccountingDateOverride = d, out error);

            case DocField.Period:
                if (value.Length == 0)
                {
                    Period = null;
                    return true;
                }

                if (CellValues.Period(value) is not { } period)
                {
                    error = $"„{value}“ не е период. Въведете месец и година, например 06.2026.";
                    return false;
                }

                Period = period;
                return true;

            case DocField.PartnerName:
                PartnerName = value;
                return true;
            case DocField.Eik:
                Eik = value;
                return true;
            case DocField.VatNumber:
                VatNumber = value.ToUpperInvariant();
                return true;
            case DocField.Currency:
                Currency = Currencies.Normalise(value);
                return true;

            case DocField.RateDate:
                return SetDate(value, d => RateDateOverride = d, out error);

            case DocField.Rate:
                if (value.Length == 0)
                {
                    RateOverride = null;
                    return true;
                }

                if (CellValues.Number(value) is not { } rate || rate <= 0m)
                {
                    error = $"„{value}“ не е курс. Въведете колко единици валута са едно евро, например 1,1616.";
                    return false;
                }

                RateOverride = rate;
                return true;

            case DocField.Payment:
                foreach (var method in PaymentMethods.All)
                    if (string.Equals(PaymentMethods.Label(method), value, StringComparison.OrdinalIgnoreCase))
                    {
                        Payment = method;
                        return true;
                    }

                var guessed = PaymentMethods.FromText(value);
                if (guessed == PaymentMethod.Unknown)
                {
                    error = $"„{value}“ не е начин на плащане (Банка, В брой, Карта).";
                    return false;
                }

                Payment = guessed;
                return true;

            case DocField.CounterAccount:
                CounterAccount = value;
                return true;
            case DocField.CashAccount:
                CashAccount = value;
                return true;
            case DocField.Reason:
                Reason = value;
                return true;
            case DocField.CashReason:
                CashReason = value;
                return true;
            case DocField.Note:
                Note = value;
                return true;
            case DocField.Note2:
                Note2 = value;
                return true;

            case DocField.Vies:
                if (value.Length == 0)
                {
                    ViesOverride = null;
                    return true;
                }

                if (!int.TryParse(value.Split(' ', '-')[0], NumberStyles.None, CultureInfo.InvariantCulture, out int vies) ||
                    !ViesTypes.IsValid(vies))
                {
                    error = $"„{value}“ не е стойност за VIES (1–4).";
                    return false;
                }

                ViesOverride = vies;
                return true;

            default:
                return false;
        }
    }

    private static bool SetDate(string value, Action<DateTime?> set, out string error)
    {
        error = "";
        if (value.Length == 0)
        {
            set(null);
            return true;
        }

        if (CellValues.Date(value) is not { } date)
        {
            error = $"„{value}“ не е дата. Въведете я като 05.06.2026.";
            return false;
        }

        set(date);
        return true;
    }
}

/// <summary>One amount of columns A/B: an account, its amount and its deal type.</summary>
public sealed class EntrySegment
{
    /// <summary>The account as written in column B.</summary>
    public required string Account { get; init; }
    public required string AccountName { get; init; }
    public required bool IsVat { get; init; }
    public required int DealType { get; init; }
    public required int Vies { get; init; }
    public required IReadOnlyList<LedgerLine> Lines { get; init; }

    /// <summary>Before rounding, in euro.</summary>
    internal decimal Raw { get; init; }

    /// <summary>In euro and cents, as written in column A.</summary>
    public decimal Amount { get; internal set; }

    /// <summary>The same in the currency of its rows; null when they are in euro, or in several currencies.</summary>
    public decimal? InCurrency { get; init; }

    /// <summary>The currency the amount is written with; empty = euro only.</summary>
    public string Currency { get; init; } = "";
}

public enum VatStatus
{
    /// <summary>No amounts at all.</summary>
    Empty,

    /// <summary>The VAT is exactly the rate.</summary>
    Exact,

    /// <summary>Off by cents, within the allowed difference.</summary>
    WithinTolerance,

    /// <summary>No VAT.</summary>
    Zero,

    /// <summary>The VAT fits no rate.</summary>
    Unresolved,
}

/// <summary>The VAT control of a part of a document — what „Проверки → ДДС" lists.</summary>
public sealed class VatGroup
{
    public required OperationDocument Document { get; init; }
    public required LedgerBucket Bucket { get; init; }
    public required IReadOnlyList<LedgerLine> Lines { get; init; }
    public required VatStatus Status { get; init; }

    public required decimal Base { get; init; }
    public required decimal Vat { get; init; }
    public required decimal? DeclaredRate { get; init; }

    /// <summary>The rate the amounts correspond to; null when none does.</summary>
    public required decimal? Rate { get; init; }

    /// <summary>The VAT this rate gives (the declared or the nearest rate when unresolved).</summary>
    public required decimal Expected { get; init; }

    /// <summary>VAT in the file minus the expected one.</summary>
    public decimal Difference => Vat - Expected;

    /// <summary>VAT as a percentage of the base; null when the base is zero.</summary>
    public decimal? Percent => Base == 0m ? null : Math.Round(Vat / Base * 100m, 2, MidpointRounding.AwayFromZero);

    public bool NeedsLook => Status is VatStatus.WithinTolerance or VatStatus.Unresolved ||
                             (Status == VatStatus.Zero && DeclaredRate > 0m);
}

/// <summary>A whole file.</summary>
/// <summary>What <see cref="OperationDocument.Capture"/> kept of a document.</summary>
public sealed class DocumentState
{
    internal DocumentState(IReadOnlyDictionary<DocField, string> fields, bool export,
        IReadOnlyList<(LedgerLine Line, IReadOnlyDictionary<LineField, string> Values)> lines)
    {
        Fields = fields;
        Export = export;
        Lines = lines;
    }

    internal IReadOnlyDictionary<DocField, string> Fields { get; }
    internal bool Export { get; }
    internal IReadOnlyList<(LedgerLine Line, IReadOnlyDictionary<LineField, string> Values)> Lines { get; }
}

public sealed class OperationBatch
{
    public required OperationKind Kind { get; init; }
    public required string SourcePath { get; init; }
    public required string SheetName { get; init; }
    public required string LayoutName { get; init; }
    public string ClientName { get; init; } = "";
    public string ClientEik { get; init; } = "";

    /// <summary>The client format the files were read with (Core/Formats); empty for an AI Accounting export.</summary>
    public string FormatId { get; init; } = "";

    /// <summary>Every file the documents come from, <see cref="SourcePath"/> first. Empty = that one only.</summary>
    public IReadOnlyList<string> SourcePaths { get; init; } = [];

    /// <summary>The files read, <see cref="SourcePath"/> first.</summary>
    public IReadOnlyList<string> Sources => SourcePaths.Count > 0 ? SourcePaths : [SourcePath];

    /// <summary>The names of the files, for a title: „a.xlsx" or „a.xlsx + b.xlsx".</summary>
    public string SourceNames => string.Join(" + ", Sources.Select(Path.GetFileName));

    public List<OperationDocument> Documents { get; } = [];

    /// <summary>Rows with content that were not read as data, with the reason.</summary>
    public List<SkippedRow> SkippedRows { get; } = [];
}

public sealed record SkippedRow(int Row, string Reason);
