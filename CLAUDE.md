# CLAUDE.md

Guidance for Claude Code when working in this folder (its own git repository).

## What this is

A separate Windows program (C#, .NET 9, WinForms) that converts AI Accounting
exports („Покупки", „Продажби", „Чуждестранни") into an import workbook for
**Microinvest Делта Pro**. The tab „Други формати" reads the files of a client's own program, for now
with a ready setup per client (`Core/Formats`, Client_1 first). It is polished here, in iterations with an accountant; once the
conversion is approved the engine moves into the owner's web edition. Keep
`MicroinvestConvert.Core` free of UI and Windows code so it can be copied there
unchanged.

**Read [`docs/PROJECT_LOG.md`](docs/PROJECT_LOG.md) first:** where things stand, how
the program works, every decision and who made it, how it was checked, what is
open. Add an entry to its §5 at the end of every session – and move §1, §6 and §7
on with it. What may not be public (the owner's words, sample files and what was
found in them, the scripts that check them) goes to `private/`, which git ignores.

## Rules that bite

- **The repository is PUBLIC.** Never commit client workbooks, names, ЕИК, VAT
  or invoice numbers, nor amounts copied from a client file. `.gitignore`
  excludes every workbook (also `Model.xls`, the vendor's sample). Tests build
  their sheets in memory with invented data (`tests/.../TestSheet.cs`, `Client1Sheet.cs`).
  Invented means invented: a number typical of a client file – a fee, a rounding case
  found in it – is a copy; the amount sweep of `private/checks` finds those.
- **`Deal_Type.md` is the contract with the accountant.** A change of a deal
  type rule changes that file in the same commit (a test compares its table
  with `DealTypes`). It is in Bulgarian; every rule has a number and a source.
- **The output is BIFF8 `.xls`, every cell of „Операции" is text – except VIES
  (O),** a number in the format General: Делта Pro refuses it as text (the owner,
  2026-12-09; `DeltaWorkbook`). Делта Pro does not read `.xlsx`. Amounts have a
  decimal dot; dates are `yyyy-MM-dd`.
- **Columns Q–AA stay empty** until the protocols are done; P = C. Both are the
  owner's decisions. **VIES (O) is never empty:** 1, unless the deal type of a
  sale says otherwise – purchases, foreign invoices and payments too (the owner,
  2026-12-09; it was empty for them until 1.3.0). Foreign invoices: the owner
  chose „invoice only" (2026-11-23).
- **Columns of the source are matched by position, never by header text** — the
  headers drift in the right part of the sales export. Two sales layouts exist
  (47 columns; 44 until July 2026); `AiFile` recognises them. The foreign export
  is the purchases one with K and AI inserted: it is accepted only when both
  headers are there, never read with the ordinary map.
- **Accounts are written as the file has them:** main account, „/", sub-account
  (4111 and 1 → 4111/1; 411/1 and 1 → 411/1/1). Digits are never split — the
  owner's decision. `AccountText` cleans only slashes and spaces that cannot mean
  anything else; whatever could mean two things is an error, not a guess.
- **What the user may do about the accounts of the file** (1.4.0, the owner's
  request): cut the main account to its first three digits (3021 and 8 → 302/8;
  `TrimAccounts`, off by default; never a client format, never the cash account
  of the settings) and send the amounts of an account in one currency to another
  account (431 in USD → 432; `CurrencyAccounts`, window „Сметки по валути"). Such
  an account is kept in its currency, also with „Само в евро". What the user
  wrote for an account always wins over the cut (`AccountCodes.Format`).
- **Purchases „без ДДС дневник" → deal type 3** (the owner's choice since 1.1.0;
  it was 1). For a supplier from abroad that is a warning (`ForeignNoDiary`): with
  a protocol the document would be in the ledger twice.
- **VAT follows every account** (`VatLines.PerAccount`, the default since 1.1.0);
  the VAT amounts of a deal type must add up to what they are as one amount —
  `DocumentProcessor.RoundSegments`.
- **A check = a code + an entry + a place that raises it:** `IssueCode`,
  `CheckCatalog`, the rule. The severity comes from the catalogue. Settings keep
  the switched-off ones by name, so an older version still reads a newer file.
  The window „Проверки" lists a new check by itself; a new page is a class in
  `App/Forms/Checks` and a line in `CheckPages`.
- **One button on the taskbar:** only `MainForm` has `ShowInTaskbar`. Every other
  window has an owner; `AppForm` hides and shows what it owns when the program is
  minimised (Windows does that for one level only).
- **Settings are shared by the open windows:** after changing one, save and call
  `AppState.RaiseSettingsChanged()`.
- One debit – many credits (sales) or many debits – one credit (purchases);
  never many to many. The `%` shorthand of `Model.xls` is not used.
- **Deal type 4 is legally „частичен данъчен кредит".** The owner's rule also
  uses it for a VAT that fits no rate, so such documents always carry a warning.
- **Everything is written in euro**, whatever the date (the owner, 2026-11-23). An
  amount is **divided** by the units for one euro – never multiplied by the reverse
  rate, which is rounded – and added up in its currency before that (`CurrencyRules`;
  dust from dividing line by line once turned a zero total negative). Foreign
  invoices keep the euro of column AI until another date or rate is chosen.
- **An amount in another currency carries it: `euro (currency|rate|fixing)`** – every
  document, by default (the owner, 2026-11-23; tying it to marked accounts in 1.2.0
  was wrong). `Model.xls` multiplies, so the rates there are euro for one unit, the
  reverse of the published ones, with the digits that give the amount back to the
  cent (`CurrencyNotation`). Every amount has its own rate when its euro are its own;
  by the official rate the rate and the fixing are the same text, or Делта Pro would
  see a difference. `::` is only for material accounts.
- **A table of rates is kept under the date written on the page**, not the one that
  was asked for: the site answers any day with its last table. When an earlier
  table is the last word is in `RateCalendar.IsFinal`. A page that is not certainly
  understood is refused (`KikInfoPage.Doubt`).
- **What happens by itself says nothing**; only a button answers with a message. No
  starting date = nothing is downloaded. Both are the owner's rules (`RatesService`).
- **The database is beside the .exe** and is never committed (`*.db`). The schema
  only grows: a new step at the end of `Database.Schema`, the old ones untouched. A
  client needs only a name.
- **Client formats** (`Core/Formats`) are recognised by the words of their headers and
  read by position. Their settings (`FormatSettings`, JSON in the database, key
  `format.<Id>`) come before every other (`ConverterOptions.Format`); their deal type
  replaces the rules (`LedgerLine.PresetDealType`) while the checks of the amounts stay.
  A new one = a class + a line in `ClientFormats.All`. It carries the header words and
  positions of a client's file, never its data; the client is `Client_<n>`, never a name.
- **Undo:** every path that corrects a document calls `EditHistory.Begin` before the
  change (grids: `BeforeEdit`; check pages: `ICheckHost.Begin`; the bulk strip; the date
  dialog) and `WorkView.Edited` after it. Without Begin the change cannot be undone.
- Protocols and other things put off are in `docs/Later.md`.
- UI text is Bulgarian. Message boxes go through `Dialogs` (Bulgarian buttons).
- Windows are laid out in code with table/flow panels at 96 DPI; every
  constructor ends with `EndLayout()` or nothing scales. `DataGridView` does not
  scale itself — use `Grid<T>`.

## Map

| Where | What |
|---|---|
| `Core/Source` | Excel reading (`WorkbookLoader`), recognition (`AiFile`), rows → documents (`AiReader`), column map (`AiColumns`), numbers that lost their zeros (`DocumentNumbers`) |
| `Core/Formats` | the files of a client's own program: `IClientFormat`, `ClientFormats` (the list, recognition), `FormatReader` (several files → one batch), `FormatSettings`, `Client1Format` |
| `Core/Model` | `OperationBatch` → `OperationDocument` → `LedgerLine` (one amount in one `LedgerBucket`, in the currency of its row); edits go through `TrySet` |
| `Core/Exchange` | exchange rates: the page, the source, which days to ask for, one download (`docs/Currency.md`) |
| `Core/Rules` | `DocumentProcessor` (run again after every edit), `PurchaseRules`, `SaleRules`, `ForeignRules`, `VatRates`, `VatCorrections`, accounts, dates, partners |
| `Core/Output` | `OperationRows` (the texts of A..AA), `CurrencyNotation` (an amount with its currency), `DeltaWorkbook` (write + read back and compare), `RatesWorkbook` (exported rates, `.xlsx`) |
| `Core/Settings` | general settings (JSON store), clients (`ClientBook`) |
| `Data` | the database: `Database` (schema), `RateStore`, `ClientStore`, `SettingStore` |
| `Core/Checks` | `CheckCatalog`: every check, its meaning, severity and the fields that answer it |
| `App` | `AppState` (settings, clients, rates), `RatesService` (when rates are downloaded, and who is told) |
| `App/Forms` | `MainForm` (start window: tabs AI Accounting and „Други формати", `IHub`), `ModuleCard`, `FormatCard`, `ModuleForm` (one window per module or format), `WorkView` (3 files), `EditHistory` (undo), `AccountingDateForm`, `CurrencyAccountsForm` (an account per currency), `FormatSettingsForm`, `RatesForm`, `ClientsForm`, `SettingsForm`, `UpdateForm` |
| `App/Forms/Checks` | `ChecksForm` and its pages; they talk to the opened file through `ICheckHost` |
| `App/Ui` | `Grid<T>` (Excel-like editing, filters), `FileDrop` (dropping files), `Controls` (`Dialogs`), `Theme` |
| `App/Updates` | `UpdateService` (GitHub releases), `UpdateInstaller` (swap of the running .exe, kept versions), `Changelog` (CHANGELOG.md inside the program, for „Какво е ново" after an update) |

A new input format only has to produce an `OperationBatch`; the file of a client is a class in
`Core/Formats` and a line in `ClientFormats.All`.

## Build, check, release

```
dotnet test
dotnet run --project src/MicroinvestConvert.App
dotnet run --project tools/MicroinvestConvert.Cli -- <file> [<file> …] --rows --issues [--out x.xls] [--no-diary 1|3|skip] [--vat total|account] [--rates x.db] [--deal N] [--file-total]
dotnet run --project tools/MicroinvestConvert.Cli -- rates x.db 01.01.2026
dotnet publish src/MicroinvestConvert.App -p:PublishProfile=win-x64
```

Run the tests alone: the windows of other programs starting meanwhile (a build, a
publish) have made window tests wait for 60 seconds and fail. The test windows take
the keyboard: what is typed on the computer meanwhile lands in them.

Pictures of every window (no client data leaves the machine):
set `MICONVERT_SHOTS=<folder>`, `MICONVERT_FILES=<file>|<file>` and
`MICONVERT_DB=<a database with rates>`, then `dotnet test --filter VisualTests`. A rehearsal of the update with two real
programs: `docs/Release.md`.

Real samples are outside this repository (the parent folder's CLAUDE.md says
where). Before and after an engine change run the CLI with `--rows` over them
and compare.

Releases: `docs/Release.md` (tag `v<Version>` → GitHub Actions). A release is
public and reaches every installed program, so the owner decides when: prepare
everything, then let them push the tag.
