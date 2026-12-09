using MicroinvestConvert.Core.Checks;
using MicroinvestConvert.Core.Exchange;
using MicroinvestConvert.Core.Formats;
using MicroinvestConvert.Core.Model;
using MicroinvestConvert.Core.Nomenclature;
using MicroinvestConvert.Core.Values;

namespace MicroinvestConvert.Core.Settings;

/// <summary>How an expected VAT amount is rounded to cents.</summary>
public enum VatRounding
{
    /// <summary>0.005 → 0.01 (математическо закръгляне).</summary>
    HalfUp,

    /// <summary>0.005 → 0.00, 0.015 → 0.02 (банково закръгляне).</summary>
    HalfEven,

    /// <summary>0.009 → 0.00 (отрязване).</summary>
    Truncate,
}

/// <summary>What column N looks like when a document has several amounts.</summary>
public enum DealTypeFormat
{
    /// <summary>One value per amount: „2;2". What the previous converter wrote.</summary>
    PerAmount,

    /// <summary>One value when all are the same („2"), otherwise one per amount.</summary>
    SingleWhenEqual,
}

/// <summary>How the VAT of a document is split over the amounts in column A.</summary>
public enum VatLines
{
    /// <summary>One VAT amount per deal type: 602;621;453/1.</summary>
    PerDealType,

    /// <summary>One VAT amount after every account: 602;453/1;621;453/1.</summary>
    PerAccount,
}

/// <summary>What happens with a purchase marked „без ДДС дневник" in the file.</summary>
public enum NoDiaryMode
{
    /// <summary>Вид сделка 1 – вътрешен оборот, not in any ledger.</summary>
    Internal,

    /// <summary>Вид сделка 3 – in the ledger, without tax credit.</summary>
    NoCredit,

    /// <summary>The document is left out of the file.</summary>
    Skip,
}

/// <summary>What an amount of a document in another currency looks like in column A.</summary>
public enum CurrencyAmounts
{
    /// <summary>„euro (currency|rate|fixing)", as Model.xls has it.</summary>
    WithCurrency,

    /// <summary>Euro only, except on the accounts that are marked with a currency.</summary>
    EuroOnly,
}

/// <summary>The settings that apply to every client.</summary>
public sealed class ConverterSettings
{
    public const string DefaultPurchaseVatAccount = "453/1";
    public const string DefaultSaleVatAccount = "453/2";

    public string PurchaseVatAccount { get; set; } = DefaultPurchaseVatAccount;
    public string SaleVatAccount { get; set; } = DefaultSaleVatAccount;

    public VatRounding Rounding { get; set; } = VatRounding.HalfUp;

    /// <summary>Allowed difference between the VAT in the file and the calculated one, for a whole document.</summary>
    public decimal TolerancePerDocument { get; set; } = 0.05m;

    /// <summary>The same for a single line of a document with many lines.</summary>
    public decimal TolerancePerLine { get; set; } = 0.01m;

    /// <summary>Column C takes the document date; the tax period of the file is ignored.</summary>
    public bool AccountingDateEqualsDocumentDate { get; set; }

    /// <summary>A document paid in cash gets a second row (РКО / ПКО).</summary>
    public bool CashRows { get; set; } = true;

    /// <summary>Used when a document is paid in cash and the file has no cash account.</summary>
    public string DefaultCashAccount { get; set; } = "";

    public DealTypeFormat DealTypeFormat { get; set; } = DealTypeFormat.PerAmount;
    public VatLines VatLines { get; set; } = VatLines.PerAccount;
    public NoDiaryMode NoDiary { get; set; } = NoDiaryMode.NoCredit;
    public CurrencyAmounts CurrencyAmounts { get; set; } = CurrencyAmounts.WithCurrency;

    /// <summary>
    /// The checks that are switched off, by the name of their code. Names and not codes, so that
    /// a file written by a newer version is still read by an older one.
    /// </summary>
    public List<string> ChecksOff { get; set; } = [];

    public bool IsOff(IssueCode code) => ChecksOff.Contains(code.ToString()) && CheckCatalog.Get(code).CanBeOff;

    public void SetOff(IssueCode code, bool off)
    {
        ChecksOff.RemoveAll(c => c == code.ToString());
        if (off && CheckCatalog.Get(code).CanBeOff) ChecksOff.Add(code.ToString());
    }

    /// <summary>Account in the file (with its analytic, e.g. 601/5) → account in Делта Pro.</summary>
    public Dictionary<string, string> Accounts { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Account in the file → the currency it is kept in, in Делта Pro; the euro for an ordinary account.</summary>
    public Dictionary<string, string> AccountCurrencies { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Account in the file and a currency → account in Делта Pro: 431 in USD → 432.</summary>
    public List<CurrencyAccount> CurrencyAccounts { get; set; } = [];

    /// <summary>The main account of the file is cut to its first three digits: 3021 and 8 → 302/8.</summary>
    public bool TrimAccounts { get; set; }

    public ConverterSettings Clone()
    {
        var copy = (ConverterSettings)MemberwiseClone();
        copy.ChecksOff = [.. ChecksOff];
        copy.Accounts = new Dictionary<string, string>(Accounts, StringComparer.OrdinalIgnoreCase);
        copy.AccountCurrencies = new Dictionary<string, string>(AccountCurrencies, StringComparer.OrdinalIgnoreCase);
        copy.CurrencyAccounts = CurrencyAccounts.Select(c => c.Clone()).ToList();
        return copy;
    }
}

/// <summary>
/// An account of the file that goes elsewhere for the amounts in one currency. The file has one
/// account for a supplier whatever the currency, and Делта Pro keeps a currency account in one
/// currency only: 431 in USD → 432.
/// </summary>
public sealed class CurrencyAccount
{
    /// <summary>As in the file, with its sub-account: 431, 601/5.</summary>
    public string Account { get; set; } = "";

    /// <summary>The code of the currency: USD.</summary>
    public string Currency { get; set; } = "";

    /// <summary>In Делта Pro.</summary>
    public string Target { get; set; } = "";

    public CurrencyAccount Clone() => (CurrencyAccount)MemberwiseClone();
}

/// <summary>The list of <see cref="CurrencyAccount"/>: one target for an account in a currency.</summary>
public static class CurrencyAccountList
{
    private static bool Is(CurrencyAccount entry, string account, string currency) =>
        string.Equals(entry.Account, AccountText.Normalise(account), StringComparison.OrdinalIgnoreCase) &&
        entry.Currency == Currencies.Normalise(currency);

    /// <summary>The account chosen for <paramref name="account"/> in <paramref name="currency"/>, or null.</summary>
    public static string? Find(this List<CurrencyAccount> list, string account, string currency) =>
        currency.Length == 0 ? null : list.Find(e => Is(e, account, currency) && e.Target.Length > 0)?.Target;

    /// <summary>Puts the target in place of any other for the same account and currency; an empty one takes it away.</summary>
    public static void Set(this List<CurrencyAccount> list, string account, string currency, string target)
    {
        list.RemoveAll(e => Is(e, account, currency));
        if (target.Length > 0)
            list.Add(new CurrencyAccount
            {
                Account = AccountText.Normalise(account), Currency = Currencies.Normalise(currency), Target = AccountText.Normalise(target),
            });
    }

    public static bool Remove(this List<CurrencyAccount> list, string account, string currency) =>
        list.RemoveAll(e => Is(e, account, currency)) > 0;

    /// <summary>A list read from a file: nothing empty, every pair once (the last wins), in a stable order.</summary>
    public static List<CurrencyAccount> Cleaned(IEnumerable<CurrencyAccount?>? list)
    {
        var clean = new List<CurrencyAccount>();
        foreach (var entry in list ?? [])
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.Account) || string.IsNullOrWhiteSpace(entry.Currency)) continue;
            clean.Set(entry.Account, entry.Currency, entry.Target ?? "");
        }

        return clean.OrderBy(e => e.Currency, StringComparer.Ordinal).ThenBy(e => e.Account, StringComparer.Ordinal).ToList();
    }
}

/// <summary>A client, and what is different for it. Empty = as for everybody. Only the name is needed.</summary>
public sealed class ClientSettings
{
    /// <summary>Given by the database; 0 = not kept yet.</summary>
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public string Eik { get; set; } = "";
    public string VatNumber { get; set; } = "";
    public string Note { get; set; } = "";

    public string PurchaseVatAccount { get; set; } = "";
    public string SaleVatAccount { get; set; } = "";
    public string CashAccount { get; set; } = "";

    /// <summary>Account in the file → account in Делта Pro.</summary>
    public Dictionary<string, string> Accounts { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Account in the file → the currency it is kept in, in Делта Pro; the euro for an ordinary account.</summary>
    public Dictionary<string, string> AccountCurrencies { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Account in the file and a currency → account in Делта Pro: 431 in USD → 432.</summary>
    public List<CurrencyAccount> CurrencyAccounts { get; set; } = [];

    /// <summary>The main accounts of its files are cut to three digits; null = as for everybody.</summary>
    public bool? TrimAccounts { get; set; }
}

/// <summary>
/// The settings in force for one file: the general ones with the exceptions of its client on top,
/// and for the file of a client format (Core/Formats) the settings of that format above all.
/// </summary>
public sealed class ConverterOptions
{
    public ConverterSettings General { get; }
    public ClientSettings? Client { get; }

    /// <summary>The settings of the client format the file was read with; null for an AI Accounting export.</summary>
    public FormatSettings? Format { get; }

    public ConverterOptions(ConverterSettings general, ClientSettings? client = null, FormatSettings? format = null)
    {
        General = general;
        Client = client;
        Format = format;
    }

    public static ConverterOptions Default => new(new ConverterSettings());

    // A format reads the files of one side only, so its one account stands for both.
    public string PurchaseVatAccount => Pick(Format?.VatAccount, Pick(Client?.PurchaseVatAccount, General.PurchaseVatAccount));
    public string SaleVatAccount => Pick(Format?.VatAccount, Pick(Client?.SaleVatAccount, General.SaleVatAccount));

    /// <summary>How the VAT is split in column A.</summary>
    public VatLines VatLines => Format?.VatLines ?? General.VatLines;

    /// <summary>For a document paid in cash, when the file has no cash account.</summary>
    public string DefaultCashAccount => Pick(Client?.CashAccount, General.DefaultCashAccount);

    /// <summary>True when a VAT account in force is not the standard 453/1 or 453/2.</summary>
    public bool HasVatAccountException =>
        PurchaseVatAccount != ConverterSettings.DefaultPurchaseVatAccount ||
        SaleVatAccount != ConverterSettings.DefaultSaleVatAccount;

    public int NoDiaryDealType =>
        General.NoDiary == NoDiaryMode.NoCredit ? DealTypes.PurchaseNoCredit : DealTypes.Internal;

    /// <summary>The account the user mapped <paramref name="key"/> to, or null.</summary>
    public string? MappedAccount(string key)
    {
        if (Client != null && Client.Accounts.TryGetValue(key, out var own) && own.Length > 0) return own;
        return General.Accounts.TryGetValue(key, out var common) && common.Length > 0 ? common : null;
    }

    /// <summary>The account the user chose for <paramref name="key"/> in <paramref name="currency"/>, or null.</summary>
    public string? CurrencyAccount(string key, string currency) =>
        Client?.CurrencyAccounts.Find(key, currency) ?? General.CurrencyAccounts.Find(key, currency);

    /// <summary>
    /// The main accounts of the file are cut to three digits – of the client, otherwise as for everybody.
    /// Never for a client format: its accounts are typed in its own settings.
    /// </summary>
    public bool TrimAccounts => Format == null && (Client?.TrimAccounts ?? General.TrimAccounts);

    /// <summary>
    /// The currency an account of the file is marked with: first as marked for the account with its
    /// sub-account, then for the account alone. The euro = an ordinary account; empty = not marked.
    /// </summary>
    public string AccountCurrency(string account, string subAccount)
    {
        string main = AccountText.Normalise(account), whole = AccountText.Join(main, subAccount);
        return OwnOrCommon(whole) ?? OwnOrCommon(main) ?? "";

        string? OwnOrCommon(string key)
        {
            if (key.Length == 0) return null;
            if (Client != null && Client.AccountCurrencies.TryGetValue(key, out var own) && own.Length > 0) return own;
            return General.AccountCurrencies.TryGetValue(key, out var common) && common.Length > 0 ? common : null;
        }
    }

    /// <summary>
    /// The same for an amount in <paramref name="currency"/>: an account chosen for a foreign currency
    /// (431 in USD → 432) is kept in it, so it is marked with it. Not for the lev: an amount in leva
    /// is only turned into euro, whatever account it is on.
    /// </summary>
    public string AccountCurrency(string account, string subAccount, string currency)
    {
        string main = AccountText.Normalise(account);
        bool kept = currency is not ("" or Currencies.Euro or Currencies.Lev) && main.Length > 0 &&
                    (CurrencyAccount(AccountText.Join(main, subAccount), currency) ?? CurrencyAccount(main, currency)) != null;
        return kept ? currency : AccountCurrency(account, subAccount);
    }

    private static string Pick(string? own, string common) => string.IsNullOrWhiteSpace(own) ? common : own;
}
