using MicroinvestConvert.Core.Settings;
using MicroinvestConvert.Core.Values;

namespace MicroinvestConvert.Core.Rules;

/// <summary>
/// Accounts as Делта Pro writes them: the main account, then every sub-account after a „/".
/// The main account is the one of the file, whatever its length: 4111 stays 4111 – unless the
/// user chose to cut it to three digits.
/// </summary>
public static class AccountCodes
{
    /// <summary>Делта Pro allows five levels under the synthetic account.</summary>
    private const int MaxLevels = 6;

    /// <summary>The digits of a synthetic account in the national chart of accounts.</summary>
    public const int SyntheticDigits = 3;

    /// <summary>
    /// The account of the file as it goes into column B. What the user chose wins: first for the
    /// currency of the amount (431 in USD → 432), then for the account in any currency – each first for
    /// the account with its sub-account, then for the account alone. Otherwise the main account of the
    /// file, cut to three digits when that is chosen (3021 and 8 → 302/8), then its sub-account.
    /// </summary>
    /// <param name="account">The main account of the file.</param>
    /// <param name="subAccount">Its sub-account; empty when there is none.</param>
    /// <param name="options">The settings in force.</param>
    /// <param name="currency">The currency of the amount; empty = whatever it is in.</param>
    /// <param name="fromFile">False for an account typed in the settings (the cash account for every file): never cut.</param>
    public static string Format(string account, string subAccount, ConverterOptions options, string currency = "", bool fromFile = true)
    {
        string main = AccountText.Normalise(account), sub = AccountText.Normalise(subAccount);
        if (main.Length == 0) return "";

        if (currency.Length > 0)
        {
            if (sub.Length > 0 && options.CurrencyAccount(AccountText.Join(main, sub), currency) is { } wholeIn) return wholeIn;
            if (options.CurrencyAccount(main, currency) is { } mainIn) return AccountText.Join(mainIn, sub);
        }

        if (sub.Length > 0 && options.MappedAccount(AccountText.Join(main, sub)) is { } whole) return whole;
        return AccountText.Join(options.MappedAccount(main) ?? (fromFile && options.TrimAccounts ? Trim(main) : main), sub);
    }

    /// <summary>
    /// The main account with its first level cut to three digits: 3021 → 302, 4111/2 → 411/2. A level
    /// of three digits or less, or with anything else than digits, stays as it is.
    /// </summary>
    public static string Trim(string main)
    {
        string first = main.Split(AccountText.Separator)[0];
        if (first.Length <= SyntheticDigits || !first.All(char.IsAsciiDigit)) return main;
        return first[..SyntheticDigits] + main[first.Length..];
    }

    /// <summary>Why the account cannot be written in column B; null when it can.</summary>
    public static string? Problem(string formatted)
    {
        if (formatted.Length == 0) return "липсва";

        // ';' '-' '%' and '|' are the grammar of columns A and B.
        foreach (char ch in formatted)
            if (!char.IsLetterOrDigit(ch) && ch != '/')
                return $"знакът „{ch}“ не е позволен";

        string[] levels = formatted.Split('/');
        if (levels.Any(l => l.Length == 0)) return "има празно ниво („//“ или „/“ в края)";
        if (levels.Length > MaxLevels) return "има повече от пет аналитични нива";
        return null;
    }
}
