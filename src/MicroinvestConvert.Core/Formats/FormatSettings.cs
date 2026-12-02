using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using MicroinvestConvert.Core.Nomenclature;
using MicroinvestConvert.Core.Settings;
using MicroinvestConvert.Core.Values;

namespace MicroinvestConvert.Core.Formats;

/// <summary>The partner written for a sale to a person: the file has a name, or nothing, and no ЕИК.</summary>
public sealed class PersonPartner
{
    /// <summary>Column D; empty = the name in the file.</summary>
    public string Name { get; set; } = "";

    /// <summary>Column E.</summary>
    public string Eik { get; set; } = "";

    /// <summary>Column F.</summary>
    public string VatNumber { get; set; } = "";
}

/// <summary>
/// What the user sets for a client format: what its files do not say – the accounts, the deal
/// type, the texts. Kept as JSON in the database, so a newer version may add to it and an older
/// one still reads it.
/// </summary>
public sealed class FormatSettings
{
    /// <summary>The name the format is shown with; empty = its id.</summary>
    public string Name { get; set; } = "";

    /// <summary>The account of the partner: Дт of a sale (411), Кт of a purchase (401).</summary>
    public string CounterAccount { get; set; } = "";

    /// <summary>The account of every amount of the file, by <see cref="FormatAmount.Key"/>.</summary>
    public Dictionary<string, string> Accounts { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The VAT account; empty = the one of „Настройки → ДДС сметки".</summary>
    public string VatAccount { get; set; } = "";

    /// <summary>Column N of every amount; 0 = by the rules (as for an AI Accounting export).</summary>
    public int DealType { get; set; }

    /// <summary>Column K.</summary>
    public string Reason { get; set; } = "";

    /// <summary>Column K of a credit note; empty = <see cref="Reason"/>.</summary>
    public string CreditNoteReason { get; set; } = "";

    /// <summary>
    /// True: every base and every VAT of the file is rounded to cents on its own, as an
    /// accountant does in Excel – the sum may then miss the total of the file by a cent or two.
    /// False: the VAT is rounded once per document and the bases take the rest, so that the
    /// document comes to the total of the file.
    /// </summary>
    public bool RoundEachAmount { get; set; } = true;

    /// <summary>How the VAT is split in column A; null = as in „Настройки → Файл".</summary>
    public VatLines? VatLines { get; set; }

    public PersonPartner Person { get; set; } = new();

    /// <summary>A company without a VAT number has its ЕИК in column F too („ДДС номер").</summary>
    public bool EikAsVatNumber { get; set; }

    /// <summary>The account of an amount of the file; empty when none is set.</summary>
    public string AccountOf(FormatAmount amount) => Accounts.TryGetValue(amount.Key, out var account) ? account : "";

    /// <summary>The deal type of every amount; null = by the rules.</summary>
    public int? PresetDealType => DealTypes.IsValid(DealType) ? DealType : null;

    public FormatSettings Clone() => new()
    {
        Name = Name,
        CounterAccount = CounterAccount,
        Accounts = new Dictionary<string, string>(Accounts, StringComparer.OrdinalIgnoreCase),
        VatAccount = VatAccount,
        DealType = DealType,
        Reason = Reason,
        CreditNoteReason = CreditNoteReason,
        RoundEachAmount = RoundEachAmount,
        VatLines = VatLines,
        Person = new PersonPartner { Name = Person.Name, Eik = Person.Eik, VatNumber = Person.VatNumber },
        EikAsVatNumber = EikAsVatNumber,
    };

    // ----- kept as text -----

    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new NameOrUnknown<VatLines>() },
    };

    /// <summary>
    /// An enum by its name. A name this version does not know – a newer one wrote it – is read as a
    /// value outside the enum, which <see cref="FromJson"/> replaces; the rest of the settings stays.
    /// </summary>
    private sealed class NameOrUnknown<T> : JsonConverter<T> where T : struct, Enum
    {
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String && Enum.TryParse(reader.GetString(), ignoreCase: true, out T named) && Enum.IsDefined(named))
                return named;
            if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int number))
                return (T)Enum.ToObject(typeof(T), number);
            if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray) reader.Skip();
            return (T)Enum.ToObject(typeof(T), -1);
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>
    /// What <see cref="ToJson"/> wrote. Nothing, or something that cannot be read, gives the
    /// defaults; an amount the file does not know takes its default account.
    /// </summary>
    public static FormatSettings FromJson(string? json, FormatSettings defaults)
    {
        FormatSettings? read = null;
        try
        {
            if (!string.IsNullOrWhiteSpace(json)) read = JsonSerializer.Deserialize<FormatSettings>(json, Json);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            // A damaged value: the defaults.
        }

        if (read == null) return defaults.Clone();

        // A hand-edited or older value may hold nulls.
        read.Name = CellValues.Clean(read.Name);
        read.CounterAccount = AccountText.Normalise(read.CounterAccount);
        read.VatAccount = AccountText.Normalise(read.VatAccount);
        read.Reason = CellValues.Clean(read.Reason);
        read.CreditNoteReason = CellValues.Clean(read.CreditNoteReason);
        read.Person ??= new PersonPartner();
        read.Person.Name = CellValues.Clean(read.Person.Name);
        read.Person.Eik = CellValues.Clean(read.Person.Eik);
        read.Person.VatNumber = CellValues.Clean(read.Person.VatNumber).ToUpperInvariant();
        if (read.DealType != 0 && !DealTypes.IsValid(read.DealType)) read.DealType = defaults.DealType;
        if (read.VatLines is { } lines && !Enum.IsDefined(lines)) read.VatLines = defaults.VatLines;

        var accounts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, account) in read.Accounts ?? [])
            if (!string.IsNullOrWhiteSpace(key)) accounts[key.Trim()] = AccountText.Normalise(account);
        foreach (var (key, account) in defaults.Accounts)
            accounts.TryAdd(key, account);
        read.Accounts = accounts;
        return read;
    }
}
