# Project log — Microinvest Конвертор

What is going on in this project: what the program does, what was decided and by whom, what was built, how it was checked and what is still open. **Read it before changing anything, and add an entry to §5 at the end of every session** (newest first).

**The repository is public.** There are no client names, ЕИК, VAT or invoice numbers, no amounts from client files and no quotes of the owner here. What cannot be here – the owner's requests word for word, the real sample files, what was found in them, and the scripts that check them – is in the folder `private/` on the owner's computer, which git ignores.

| Document | What is in it |
|---|---|
| [`../Deal_Type.md`](../Deal_Type.md) | every rule for column N and VIES, for the accountant to confirm (Bulgarian) |
| [`Output_Format.md`](Output_Format.md) | the file for Делта Pro, column by column (Bulgarian) |
| [`Currency.md`](Currency.md) | currency, exchange rates, the database, the clients (Bulgarian) |
| [`Later.md`](Later.md) | what is put off, with what is known about it: protocols, quantities, free formats (Bulgarian) |
| [`Release.md`](Release.md) | how a version is published, and the rehearsal of an update (Bulgarian) |
| [`../CLAUDE.md`](../CLAUDE.md) | the rules for whoever changes the code |
| [`../CHANGELOG.md`](../CHANGELOG.md) | what the user is told about every version (Bulgarian) |

---

## 1. Where things stand (2026-12-09)

| | |
|---|---|
| **Published** | **1.1.0** (tag `v1.1.0`, commit `3799606`), **1.1.1** (tag `v1.1.1`, commit `b41f29c`), **1.2.0** (tag `v1.2.0`, the code is commit `c5c09ab`) – currency, exchange rates, a database, clients, **1.2.1** (tag `v1.2.1`, the code is commit `150d098`) – amounts in another currency are written with it, **1.2.2** (tag `v1.2.2`, the code is commit `bc0b98a`) – the rates of a currency and their export – and **1.3.0** (tag `v1.3.0`, the code is commit `24ea716`) – „Други формати“. 1.0.0 was only ever a program on the owner's computer |
| **Ready, not published** | **1.4.0** – VIES (O) always filled and written as a number; on request the main account of the file cut to three digits; another account for the amounts in one currency („Сметки по валути“). It waits for the owner's word |
| **Modules** | Покупки, Продажби, Чуждестранни – exports of AI Accounting → `.xls` for Делта Pro, everything in euro. **1.3.0** adds „Други формати“ – the files of a client's own program, read with a setup made for it; the first is Client_1 (sales: invoices and credit notes) |
| **Tests** | 714 on the computer (1.3.0: 679, green on GitHub too) |
| **With the accountant** | `Deal_Type.md`: 80 rows with a box to tick, 30 questions – См1–См5 (the accounts of the file) are new in 1.4.0. Nothing has come back from the accountant yet; В5, В17, В19, В20, В23, В27 and В28 carry the owner's decision (В19 and В28 since 2026-12-09) |
| **Never done yet** | **importing a file of 1.4.0 into Делта Pro.** A test with Делта Pro found what 1.4.0 changes (2026-12-09) |
| **Update in the program** | works: the owner's copy followed every release from inside the program, 1.1.0 → 1.1.1 → 1.2.0 → 1.2.1 → 1.2.2 → 1.3.0, the last one the very file that was published; the three before it are kept |
| **Next** | **the owner's word on 1.4.0** – a release, and whether „Сметки по валути“ marks the right currencies (§7); then its import into Делта Pro; the accountant on 1.2.2 and В30 (what comes back goes into `Deal_Type.md` §8); then the dynamic setup (`Later.md`) and §7 |

---

## 2. What the program is

A Windows program – one `.exe`, nothing to install – that turns the Excel exports of the AI Accounting platform into the `.xls` that Microinvest Делта Pro reads with **Операции → Импорт на операции → Импорт от Excel**. Since 1.3.0 also the files of a client's own program, in the tab „Други формати“ – for now with a ready setup per client (`Core/Formats`).

It is a spin-off. The mapping to Делта Pro comes from the owner, who is not an accountant, so it is polished here in rounds with one. When the conversion is approved, the engine (`MicroinvestConvert.Core`: no windows, no Windows) is copied unchanged into the owner's web edition. It is on GitHub from the start because the program updates itself from the releases there; that is also why the repository has to stay public.

| Project | What it is | Size |
|---|---|---|
| `src/MicroinvestConvert.Core` | reading, client formats, rules, checks, writing, exchange rates | 43 files, 6 300 lines |
| `src/MicroinvestConvert.Data` | the database | 4 files, 480 lines |
| `src/MicroinvestConvert.App` | the windows and the update | 36 files, 8 300 lines |
| `tools/MicroinvestConvert.Cli` | `miconvert <file> [<file> …] --rows --issues` for comparing two versions; `miconvert rates` | 1 file |
| `tests/MicroinvestConvert.Tests` | 714 tests, all with invented data | 22 files, 8 500 lines |

.NET 9, WinForms, xUnit; ExcelDataReader reads, NPOI writes the old `.xls`, SQLite (Microsoft.Data.Sqlite) keeps the rates and the clients.

---

## 3. How it works

### 3.1 The path of a file

1. **In.** Dropped on the start window, on the card of a module or on its window, chosen with the button, or given to the `.exe` (`App/Ui/FileDrop.cs`). Several at once go to their modules; the second file for the same module is reported and not opened. The files of a client format go together to the window of that format; beside files already open there it is asked whether to add them. A program started as administrator takes drops the older way (`WM_DROPFILES`), because Windows does not let Explorer use the usual one.
2. **Opened.** `WorkbookLoader` copies the file into memory – it may be open in Excel – and reads the visible sheets.
3. **Recognised.** `AiFile` looks for the row where the platform numbers its columns (`1 | 2 | 2.1 | 3`) and picks the layout. Columns are then read **by position**, because the header texts drift.

   | Export | Columns | Told by |
   |---|---|---|
   | Покупки | 43 | „купувач“ / „доставчик“ in the header |
   | Продажби | 47; 44 until July 2026 | „дневник“ / „клиент“; which layout – by the column of „освободени“ |
   | Чуждестранни | 45 | **both** K „VAT“ and AI „евро“. Without them it is refused: read with the map of Покупки every account would come from a neighbouring column without any error |
   | Протоколи | – | refused, for a later version |
   | Client_1 (invoices; credit notes) | 13; 15 | the words of their headers in the first ten rows (`Client1Format`); several files of one format are read as one, invoices first |

4. **Read.** `AiReader` joins the rows of a document (№, type, number, partner). Every amount becomes one `LedgerLine` in one `LedgerBucket` – the ledger column it was found in – and in the currency of its row; a row with amounts in several columns is split. Nothing is decided here. A client format reads its own rows into the same `LedgerLine`s; its settings give the accounts and the deal type (`LedgerLine.PresetDealType`, which stands instead of the rules).
5. **Decided.** `DocumentProcessor` goes over the document: who and what → accounting date → how it becomes euro (`CurrencyRules`) → deal types (`PurchaseRules`, `SaleRules`, `ForeignRules`) → accounts → the amounts of columns A and B → totals → duplicates and exchange rates → the checks that are off or ticked. It keeps no state and runs again after every correction.
6. **Looked at and corrected.** In the windows; every correction goes through `TrySet`, can be taken back to what the file says, and undone step by step (`EditHistory`, 20 steps).
7. **Written.** `OperationRows` makes the texts of columns A–AA, `DeltaWorkbook` writes the `.xls` aside and swaps it in, then reads it back and compares every cell with what had to be written; a difference is reported. Every cell is text, except VIES (O): a number in the format General since 1.4.0, because Делта Pro does not take it as text.

### 3.2 The modules

| | Покупки | Продажби | Чуждестранни | Client_1 („Други формати“) |
|---|---|---|---|---|
| Entry (A, B) | many debits – one credit | one debit – many credits | many debits – one credit | one debit – many credits |
| Amounts from | AB, AC/AD, AE/AF, AG | AB–AK | Z; in euro from AI | goods and courier, base and VAT of each |
| Currency | by the official rate of the date, or of another date | the same | AI, or the rate of another date | euro |
| Deal type (N) | AB → 3 · AC/AD: VAT is 20% or 9% → 2, no VAT → 3, fits no rate → 4 with a warning · AE/AF → 4 · AG = ДА → 3 · чл. 163а → held back | by the ledger column: 7, 11, 12, 13, 14, 15, 16, 17; nothing there → 1 with a warning | always 1 | one for all amounts, from its settings: 1 by default; „по правилата“ → 7 |
| VAT | 453/1, after every account | 453/2, after every account | none: the protocol is entered in Делта Pro | its own (4532 by default), one amount per deal type |
| VIES (O) | 1 (empty until 1.3.0) | 1; with 13 → 2; with 15 → 4 | 1 (empty until 1.3.0) | 1 |
| Paid in cash | second row РКО, N = 1, O = 1 | second row ПКО, N = 1, O = 1 | second row РКО, N = 1, O = 1 | – (the files do not say) |
| Protocol (Q–AA) | empty | empty | empty | empty |

Every rule has a number in `Deal_Type.md` (П1–П17, Ч1–Ч8, Вл1–Вл12, ПР1–ПР13, ДФ1–ДФ3), with where it comes from.

### 3.3 Accounts, dates, amounts

- **Accounts** are written as the file has them: main, „/“, sub. 4111 stays 4111; 4111 and 1 is 4111/1; 411/1 and 1 is 411/1/1. Only slashes and spaces that cannot mean anything else are cleaned; `411 1` or `411.1` is an error, not a guess. Where Делта Pro has another number, it is set once in „Проверки → Сметки“, for the client or for everybody.
- **The user's choices about accounts** (since 1.4.0). *The first three digits:* on request the main account of the file is cut to three digits and its sub-account stays – 3021 and 8 is 302/8, 4111 is 411; for the client or for everybody, in „Проверки → Сметки“, „Фирми“ or „Настройки → Сметки“. An account typed by the user stays whole, and so does the cash account of the settings; a client format is never cut. *An account for a currency:* „Сметки по валути“ lists every account of the file once for every currency it comes in – 431 in EUR and 431 in USD – and the USD can go to 432. The supplier or client and the cash account follow the currency of the document, an account of a row that of its row; a document in several currencies keeps the common account for its partner. What is chosen for a currency comes before everything else (`AccountCodes.Format`).
- **Accounting date (C)** is the first day of the tax period, but never before the document; a document from a month after its period is an error. With „Сч. дата = дата на документа“ it is the document date. „Сч. дата…“ sets it for the chosen or all shown documents: one date (never before a document), the date of each, or back to the rule. **P = C.**
- **Cents.** Every amount is rounded on its own. First the VAT amounts of a deal type add up to what they are as one amount, then the bases take the rest, so the document always adds up to its total (`RoundSegments`). Client_1 by default rounds every base and VAT of its file on its own, as the accountant did by hand: its program writes more than two decimals, so a document may miss the total of the file by a cent; „Суми“ in its settings switches to the way above.
- **Everything is in euro** (since 1.2.0), whatever the date. An amount in another currency is **divided** by the units for one euro on the date of the document – or on another day, or by a typed rate; leva by 1.95583. Amounts are added up in their currency first and divided once. Foreign invoices keep the euro of AI until another date or rate is chosen, and are compared with the official rate. [`Currency.md`](Currency.md)
- **The currency in column A** (since 1.2.1). Every amount of a document in another currency carries it as in `Model.xls`: `euro (currency|rate|fixing)`, the payment row too. The sample multiplies, so the rates are euro for one unit – with as many digits as give the amount back to the cent. Leva and documents in several currencies are in euro only; so is everything with the setting, or an account marked with EUR in „Проверки → Сметки“. An account marked with a currency takes only documents in it. An account chosen for a currency in „Сметки по валути“ is kept in it: its amounts carry the currency also with the setting „Само в евро“ – but not one chosen for leva (since 1.4.0).

### 3.4 When a document is not written

A missing number, date, type or account; an account that cannot be written; cash without a cash account; a period before the document; another currency without a rate; чл. 163а; or the tick taken off. Everything else is written, if need be with a warning.

### 3.5 The windows

| Window | What it is for |
|---|---|
| Start (`MainForm`) | two tabs, opened on the one used last: AI Accounting – a card per module with a place to drop the file and the last files – and „Други формати“ – Приходи and Разходи, each with its setups (`FormatCard`); **the days there are exchange rates for**, Видове сделки, Фирми, Валутни курсове, Настройки, Обновяване. The only window on the taskbar |
| Module (`ModuleForm` + `WorkView`) | one per module and one per client format (for all its files), all may be open at once. Documents, the rows of the chosen one, how it will be posted, the exact rows of the file, what was read. „← Начало“ hides it with its file and corrections |
| The grids (`Grid<T>`) | as in Excel: a block pasted over a larger selection is repeated; Ctrl+D and Ctrl+R fill; Ctrl+Z and „Отмени“ undo, 20 steps, also what was corrected in „Проверки“; a filter on every column of the documents (Ctrl+Shift+L takes them off); Ctrl+F goes to the search |
| Сч. дата… (`AccountingDateForm`) | the accounting date of the chosen or of all shown documents |
| Сметки по валути (`CurrencyAccountsForm`) | from the toolbar of a file with a document in another currency, and from „Проверки → Сметки“: every account of the file once for every currency it comes in, with its role, documents and the common account; the account in Делта Pro for each, typed, pasted or filled as in Excel; the rows in a currency other than euro coloured; kept for the client or for everybody (since 1.4.0) |
| Настройки на формата (`FormatSettingsForm`) | of a client format: its name, Дт and the Кт of each amount, the VAT account and how VAT is split, the deal type, the texts of K, the rounding, the partner for a person; kept in the database |
| Проверки (`ChecksForm`) | beside the module; what is changed in one shows in the other. Pages: Всички проверки · ДДС · Вид сделка · Сметки · Контрагенти (without ДДС for Чуждестранни) |
| Валутни курсове (`RatesForm`) | the starting date, by itself at the start or with the button; the rates of a day, or of a currency – every day, three months back, three calendar months; export to Excel |
| Фирми (`ClientsForm`) | the clients in the database; made with a name only. For each: its VAT and cash accounts, whether its main accounts are cut to three digits („Осн. сметка“), its accounts under another number, in a currency or for a currency |
| Настройки, Видове сделки, Обновяване, Какво е ново | small windows over the one they were opened from |

A setting changed in one window is in force in all open ones. Corrections live only in memory until the file is written; leaving them behind is asked about.

### 3.6 The checks (49 since 1.2.0)

An **error** holds the document back and cannot be switched off. A **warning** can be ticked off as seen – until what it says changes – or switched off for good. An **info** only tells. П = Покупки, Пр = Продажби, Ч = Чуждестранни. A new check is a code in `IssueCode`, an entry in `CheckCatalog` and the place in the rules that raises it; the window lists it by itself. A new page is a class in `App/Forms/Checks` and a line in `CheckPages`.

| About | Check | Kind | Modules |
|---|---|---|---|
| Документ | Липсва вид на документа | ✖ error | П, Пр, Ч |
|  | Видът и кодът не съвпадат | ⚠ warning | П, Пр, Ч |
|  | Липсва номер на документ | ✖ error | П, Пр, Ч |
|  | Номер, допълнен до 10 знака | info | П, Пр, Ч |
|  | Дублиран документ | ⚠ warning | П, Пр, Ч |
|  | Липсва основание | ⚠ warning | П, Пр, Ч |
|  | Основание от името на сметката | info | П, Пр, Ч |
| Дати | Липсва дата на документа | ✖ error | П, Пр, Ч |
|  | Липсва данъчен период | ⚠ warning | П, Пр, Ч |
|  | Периодът е преди датата на документа | ✖ error | П, Пр, Ч |
| Контрагент | Липсва име на контрагент | ⚠ warning | П, Пр, Ч |
|  | ЕИК с грешна контролна цифра | ⚠ warning | П, Пр |
|  | Номерът не е български ЕИК | ⚠ warning | П, Пр |
|  | Чужд доставчик в дневника | ⚠ warning | П |
|  | Български доставчик | ⚠ warning | Ч |
|  | VIES без ДДС номер от ЕС | ⚠ warning | Пр |
| Сметки | Липсва счетоводна сметка | ✖ error | П, Пр, Ч |
|  | Липсва сметка на контрагента | ✖ error | П, Пр, Ч |
|  | Плащане в брой без каса | ✖ error | П, Пр, Ч |
|  | Неправилна сметка | ✖ error | П, Пр, Ч |
| Суми | Сборът се различава от общата сума | ⚠ warning | П, Пр |
|  | Нулев документ | ⚠ warning | П, Пр, Ч |
|  | Отрицателна сума без кредитно известие | ⚠ warning | П, Пр, Ч |
|  | Кредитно известие с положителни суми | info | П, Пр, Ч |
|  | ДДС на чуждия доставчик е в стойността | info | Ч |
| Валута | Няма курс към еврото | ✖ error | П, Пр, Ч |
|  | Различава се от официалния курс | ⚠ warning | П, Пр, Ч |
|  | Сумата в евро се различава от фактурата | ⚠ warning | Ч |
|  | Необичаен курс към еврото | ⚠ warning | Ч |
|  | Сметка в друга валута | ⚠ warning | П, Пр, Ч |
|  | Кредитно известие по курса за датата му | info | П, Пр, Ч |
|  | Превалутирано в евро | info | П, Пр, Ч |
| ДДС | ДДС не отговаря на ставка | ⚠ warning | П |
|  | Обявена ставка, но без ДДС | ⚠ warning | П, Пр |
|  | Сумите отговарят на друга ставка | ⚠ warning | П |
|  | ДДС не отговаря на ставката | ⚠ warning | Пр |
|  | ДДС при вид сделка без ДДС | ⚠ warning | Пр |
|  | ДДС с разлика от центове | info | П, Пр |
| Вид сделка | „Без ДДС дневник“ | info | П |
|  | „Без дневник“, а има суми за дневника | ⚠ warning | П |
|  | Чужд доставчик „без дневник“ с вид 3 | ⚠ warning | П |
|  | Не е отбелязан „без ДДС дневник“ | ⚠ warning | Ч |
|  | Продажба извън дневника | ⚠ warning | Пр |
|  | Няма избрано третиране | ⚠ warning | П |
|  | Обратно начисляване по чл. 163а | ✖ error | П |
|  | Ред със суми в няколко колони | info | П, Пр |
|  | Друга клетка в дневника | ⚠ warning | Пр |
|  | Различен VIES в един документ | ⚠ warning | Пр |
|  | Вид сделка, зададен ръчно | info | П, Пр, Ч |

### 3.7 Settings and their defaults

| Setting | Default | Since |
|---|---|---|
| ДДС сметки | 453/1 purchases, 453/2 sales; an exception per client | 1.0.0 |
| Вид сделка (N) for several amounts | one value for each amount (`2;2`) | 1.0.0 |
| ДДС в сумите (A) | **after every account** (`601;453/1;602;453/1`) | **1.1.0** – before: one amount for the deal type |
| Покупки „без ДДС дневник“ | **3** – in the ledger, к. 9 | **1.1.0** – before: 1 |
| VAT rounding and allowed difference | half up; 0.05 a document, 0.01 a row | 1.0.0 |
| Сч. дата = дата на документа | off | 1.0.0 |
| Second row for cash; cash account when the file has none | on; none | 1.0.0 |
| Checks that are off; accounts under another number | none | 1.1.0; 1.0.0 |
| **The main account of the file – only its first three digits** | off; an exception per client | **1.4.0** |
| **Accounts for a currency** („Сметки по валути“) | none | **1.4.0**, for everybody in `settings.json`, for a client in the database |
| **Starting date of the exchange rates** | **empty = nothing is downloaded** | 1.2.0, in the database |
| Exchange rates by themselves at the start | on (with an empty date it does nothing) | 1.2.0, in the database |
| **Документ във валута (A)** | **with its currency**: `евро (валута\|курс\|фиксинг)` | **1.2.1** – before: only on marked accounts |
| Accounts marked with a currency, or with EUR | none | 1.2.0; EUR for everybody too since 1.2.1 |
| Look for a new version at the start; open the file after writing | on | 1.0.0 |

Settings written by 1.0.0 move to the two new defaults when they still hold the old ones (`SettingsFile.Version` 1 → 2).

### 3.8 Updates

At the start the program asks GitHub for the latest release – anonymously, nothing about the user is sent. „Обнови“ downloads the zip, refuses it without the SHA-256 that GitHub publishes, renames the running `.exe` aside, puts the new one in its place and restarts. The last three versions are kept and can be gone back to. From 1.1.1 the first start of another version says which one it replaced and shows the notes of everything since. `MicroinvestConvert.exe --update` does the same without a window.

A pushed tag `vX.Y.Z` makes the release (`.github/workflows/release.yml`): it has to match `<Version>`, the tests run, one `.exe` is built and zipped, and the notes come from `CHANGELOG.md`. Every installed program sees the latest release, so **the owner allows each one**.

### 3.9 What is kept on a computer

| Where | What |
|---|---|
| beside the `.exe`: `MicroinvestConvert.db` | exchange rates; the clients the user makes, with their accounts; the starting date. In `%LocalAppData%\MicroinvestConvert` when that folder cannot be written; one that is only busy is not passed over – the start window says so |
| `%AppData%\MicroinvestConvert\settings.json` | the settings and the paths of the last files |
| `%LocalAppData%\MicroinvestConvert` | `Updates` – a download in progress, `Versions` – the previous versions, `Logs` – unexpected errors |
| – | no files of clients: files are written only where the user says |

### 3.10 Exchange rates

`KikInfoSource` takes one page a day from kik-info.com; `KikInfoPage` reads it and refuses what it does not certainly understand; `RateCalendar` says which days to ask for and which answers are for good; `RateUpdater` does one download (the newest day first, four pages at a time, what was taken stays); `RateStore` keeps the tables; `RatesService` decides when, and who is told. Two rules hold it together:

- **The date is the one written on the page.** The site answers every day with its last table: on a weekend, before today's is out, and for any day to come. An earlier table is the last word for a day only when a later one exists already, or on a weekend after its Friday.
- **What happens by itself says nothing.** At the start, when a file is opened and when a date is typed, a failure is only written in „Валутни курсове“. The button answers with one of three messages: no internet, the site is not found, the page is not recognised. Without a starting date nothing happens by itself at all.

---

## 4. What was decided

**By the owner** (2026-11-23):

| Decision | Where it shows |
|---|---|
| A separate program, on GitHub from the first day, with an update; later back into the web edition | the whole repository |
| First the two richest files: AI Accounting purchases and sales | 1.0.0 |
| Account = main „/“ sub, exactly as in the file. The first version split 4111 into 411/1; that was rejected the same day | `AccountText`, В17 |
| The `%` shorthand of the sample is not used; VAT goes to 453/1 and 453/2, and these change only in a separate window | Настройки → ДДС сметки |
| Purchases by the calculated VAT: 20% or 9% → 2, none → 3, anything else → 4. 5 and 6 are not made | П2–П11 |
| Sales by the ledger column; VIES by the deal type only for sales (the rest: empty until 1.3.0, 1 since 1.4.0) | ПР1–ПР9, §5 of `Deal_Type.md` |
| P = C; R, T, U and everything from V on stay empty (Q and S are part of the same protocol block, so they do too) | `Output_Format.md` |
| Currency conversion only noted for now | `Later.md` |
| VAT after every account | В23, since 1.1.0 |
| Purchases outside the VAT ledger are 3 (1 in 1.0.0, kept then because nobody could confirm it) | П4, since 1.1.0 |
| Foreign invoices: **only the invoice**, N = 1; the protocol is entered in Делта Pro | Ч1, Ч2, В20, since 1.1.0 |
| Every module in its own window, one button on the taskbar, dropping files, a window with the checks | since 1.1.0 |
| Every release is allowed on its own: 1.1.0, 1.1.1, 1.2.0, 1.2.1, 1.2.2 and 1.3.0 were | the releases |
| **Always euro**, for every client and date | `CurrencyRules`, Вл1, В27, since 1.2.0 |
| Rates from the site of the owner's own script; a starting date, empty by default = do nothing; by itself at the start or with the button | `RatesService`, `RatesForm` |
| By itself no message; with the button „no internet“ and „the site is not found“; nothing needless | `RatesService`, 1.2.0 |
| A column with the date of the rate: another date brings its rate by itself | `WorkView.Documents` |
| The days there are rates for, on the start window | `MainForm` |
| A database beside the program; a client is made freely, without an ЕИК | `MicroinvestConvert.Data`, `ClientsForm` |
| „Валутни курсове“ opens from the start form; a chosen currency – all days, three months back from its last rate, three calendar months up to it; what is shown can be exported | `RatesForm`, `RateCalendar.PeriodOf`, `RatesWorkbook`, since 1.2.2 |
| **Amounts in another currency are written with it**, as the footnote of `Model.xls` says. 1.2.0 did it only for marked accounts; that was rejected the same day | `CurrencyNotation`, Вл10, since 1.2.1 |
| **VIES (O) is never empty** (2026-12-09): 1 wherever nothing else is said – purchases, foreign invoices, payments | `OperationRows.Vies`, `Deal_Type.md` §5 and В19, since 1.4.0 |
| **Column O in the format General**, as a number: Делта Pro does not take it as text. Only this column changes (2026-12-09) | `DeltaWorkbook`, since 1.4.0 |
| **The main account cut to its first three digits, when the user chooses so** – 3021 and 8 → 302/8 (2026-12-09) | `AccountCodes.Trim`, См2 |
| **Another account for the amounts of an account in one currency** (2026-12-09): a window like Excel that lists an account once per currency, marks the currencies, and keeps the choice | `CurrencyAccountsForm`, См4, В28 |
| **„Други формати“** (2026-12-02): a tab of its own with Приходи and Разходи apart; ready setups chosen from a list first, the dynamic setup after them; the accounts of a format in its settings, the VAT accounts apart; the accounting dates as in Scheti; an Excel feel in the grid | `FormatCard`, `FormatSettingsForm`, `AccountingDateForm`, `Grid<T>` |

**Assumed here, waiting for an accountant** (the number is the question or the rule in `Deal_Type.md`):

| Assumption | Number |
|---|---|
| 7 is к. 11 and 12 of the sales ledger; к. 10 is the total VAT | В1 |
| A VAT that fits no rate is written as 4, with a warning – by law 4 is partial tax credit | В2, В3 |
| 10 = к. 16, 14 = к. 21, 17 = к. 24, 18 = к. 25 with VIES 3, 16 = к. 23 | В7–В9 |
| Several values in N and O are separated with „;“ | В10, В11 |
| T and U are the date and VAT of the protocol; the month in P is what postpones a tax credit; R is к. 8а | В12–В14 |
| РКО and ПКО are numbered `РКО-` + the number of the document | В15 |
| A supplier without a number has 999999999999999 in E and nothing in F, like two different partners in the vendor's sample | В21 |
| VAT of a foreign supplier stays in the expense | В22 |
| Differences up to 0.05 a document and 0.01 a row are cents, not another rate | П8 |
| The rate is of the date of the document; on weekends and holidays the last one published | В25, Вл4 |
| A credit note is converted by the rate of its own date | В26 |
| The rate in column A is euro for one unit, because the sample multiplies | В24, Вл11 |
| Several amounts in a currency carry it each, with `;` – `::` is only for material accounts | В29 |
| Client_1: deal type 1, as in the manual import; credit notes like the invoices | ДФ1–ДФ3, В30 |
| Client_1: E is the ЕИК without the country code; a firm without a VAT number has its ЕИК in F too | §7 |
| „Сметки по валути“ marks the rows in a currency **other than euro** (the request said other than USD; the base currency is euro) | §7 |
| An account chosen for a currency is kept in it: its amounts carry the currency also with „Само в евро“; one for leva only changes the account | См5 |
| What the user typed for an account wins over the cut; the cash account of the settings and the accounts of a client format are never cut; only a first level of more than three digits is cut | См2 |
| The partner and the cash account follow the currency of the document; a document in several currencies keeps the common account for its partner | См4 |
| Two values in O (`2;4`) stay a text cell, with the warning – a number cannot hold them | В11 |

---

## 5. Log

### 2026-12-09 — 1.4.0 (ready, not published): VIES always filled, and what the user may do about the accounts

- **Asked** after a test with Делта Pro: VIES (O) always filled – 1 where it was empty; column O in the format General, because Делта Pro does not take it as text, and no other column changed; the user to have a say about the accounts of the file: on request only the first three digits of the main account (3021 and 8 → 302/8), and another account for the amounts in one currency (431 in EUR and in USD – the USD to 432) in a new window that feels like Excel, lists every account once per currency, marks the currencies and keeps the choice.
- **Built – engine:**
  - `OperationRows.Vies`: 1 for every row that had nothing – purchases, foreign invoices, the payment rows;
  - `DeltaWorkbook`: O is a number in the format General (`2;4` stays text, in General too); the check after writing tells a number from a text;
  - `AccountCodes.Format` with the currency of the amount and `AccountCodes.Trim`; `ConverterOptions.TrimAccounts`, `CurrencyAccount`, `AccountCurrency` with a currency; `OperationDocument.DocumentCurrency`; `DocumentProcessor` looks every account up in its currency;
  - settings: `TrimAccounts` and `CurrencyAccounts` for everybody (`settings.json`) and per client – a new step of the database adds a column and the table `ClientCurrencyAccounts`; an older version reads both files as before;
  - the CLI takes `--trim` and `--account-for 401:USD=402`.
- **Built – windows:** „Сметки по валути“ (`CurrencyAccountsForm`) – from the toolbar and from „Проверки → Сметки“; on „Проверки → Сметки“ the box for the first three digits, shown before it is kept; in „Фирми“ the column „Осн. сметка“ and accounts for a currency; in „Настройки → Сметки“ the box for everybody and a column „За валута“; „Видове сделки“ and the details of a document show VIES 1 for purchases.
- **Decided here** – the owner has not seen it yet: the rows marked are those in a currency other than euro (the request said USD; euro is the base); an account for a currency is kept in it, also with „Само в евро“ – leva excepted; the rest is in §4 under „Assumed here“.
- **Found and fixed on the way:** with the box for three digits ticked, a row of „Проверки → Сметки“ typed back to the account of the file was not kept and would have been cut (a test found it before anything was committed).
- **Verified:** §6.
- **Not published:** waiting for the owner.

### 2026-12-02 — 1.3.0: „Други формати“, the files of a client's own program – Client_1 first

- **Asked:** a new tab, as in the Scheti converter, with Приходи and Разходи apart. The goal is a dynamic setup; first a ready one for the files of one client (Client_1: invoices and credit notes from its own program, which an accountant had imported by hand), offered in a list of setups. Settings for the debit and credit accounts, the VAT accounts apart; the accounting dates as in Scheti; an Excel feel in the grid.
- **Found out first** (the files and what is in them are in `private/`): only the first sheet of each workbook is the client's – the others are the accountant's work; one row per document, goods and courier apart, each with its base and VAT; the amounts have more than two decimals and the accountant rounded each on its own, so a document can miss the total of the file by a cent; numbers typed as numbers have lost their leading zeros; a person has no ЕИК, or nines, or ones.
- **Built – engine:**
  - `Core/Formats`: `IClientFormat` (recognises a sheet by the words of its headers, reads it by position), `ClientFormats` (the list), `FormatReader` (several files → one batch, invoices first), `FormatSettings`, `Client1Format`;
  - the settings of a format are JSON in the database (`format.<Id>`); a name this version does not know falls back to its default, and the rest stays;
  - `LedgerLine.PresetDealType`: the deal type of a format stands instead of the rules, the checks of the amounts stay; `ConverterOptions.Format`: its VAT account and split come before the general settings;
  - `DocumentNumbers`: the leading zeros put back, now for both readers;
  - the CLI takes several files, `--deal` and `--file-total`.
- **Built – windows:** the tab „Други формати“ – a card for Приходи and one for Разходи (no setup for разходи yet); the start window opens on the tab used last; a window per format for all its files; „Настройки на формата“; „Сч. дата…“ for the chosen or all shown documents; the grid as in Excel – a block pasted over a larger selection is repeated, Ctrl+D and Ctrl+R, Ctrl+Z and „Отмени“ (20 steps, the corrections in „Проверки“ too), a filter on every column of the documents.
- **Decided here** – the owner has not seen it yet:
  - the defaults of Client_1 are what the accountant imported by hand: 411 – 7021 for the goods, 7031 for the courier, 4532; deal type 1; the VAT as one amount per deal type; each amount rounded; a person is „Население“ with 1111111111; a firm without a VAT number has its ЕИК in F too;
  - credit notes are written as they are, with a minus, with „Към ф-ра № … от …“ as their note;
  - E is the ЕИК without the country code, F the VAT number – the manual import had `BG…` in E for some firms;
  - the files of a format go to its window wherever they are dropped; beside open ones it is asked whether to add them; changed settings read the files again, and corrections are asked about first.
- **Found and fixed on the way:**
  - the list of setups showed a new name only after the window was opened again;
  - „Сч. дата…“ set a date on documents that already had it by the rule;
  - corrections made in „Проверки“ could not be undone, and a correction that announced nothing could be joined to the next one;
  - one unknown name in the settings of a format would have thrown all of them away;
  - the funnels of the filters took the room of the header texts; a longer subtitle was cut off;
  - four lines of the new tests had amounts that also stand in the files of Client_1 (§8) – changed before anything was committed.
- **Found, not changed:** `settings.json` reads its enums strictly (§8); the exceptions of a client („Фирми“) reach the file of a format by the format's name, so renaming it loses them (`Later.md`).
- **Verified:** §6.
- **Published:** tag `v1.3.0`, with the owner's permission, for the owner to test it. The code was pushed first, and the tag was set when it was green on GitHub (`24ea716`). The code of 1.2.2 was offered 1.3.0 by GitHub, downloaded it, accepted the checksum and installed it over a copy of the published 1.2.2.
- **Closed:** waiting for feedback on 1.3.0. The owner's copy had already updated itself to it from inside the program – the published file, with no error report.

### 2026-11-24 — 1.2.2: what „Валутни курсове“ shows, and its export

- **Asked:** to open the window from the start form; beside the rates of a day also those of a chosen currency, of a chosen currency three months back from the last day there is, and for three calendar months up to it (on 24.11.2026, with rates until the 23rd: from 1 September); to export what is shown, for the accountants to verify.
- **Built:** `RateView` and `RateCalendar.PeriodOf`; `RatesWorkbook` (`.xlsx`, dates and numbers); the choice in `RatesForm`; the window in the header of the start window – until now there was only a button without a border at the bottom, which did not look like one.
- **Decided here:** the end of a period is the last day of the chosen currency, not of all; how many days of it there are is said when not all; weekends are shown with the day their rate is from; the export is in the order of the screen, and opens when „Отвори след запис“ is on – no message.
- **Found on the way:** the window tests cannot run while the computer is locked (§8). The program can: it opened a file on a locked screen without an error, so nothing was changed for it.
- **Verified:** the workbook opened in Excel itself; §6.
- **Published:** tag `v1.2.2`, with the owner's permission. The code was pushed first, and the tag was set when it was green on GitHub (`bc0b98a`).

### 2026-11-23 (7) — 1.2.1: amounts in another currency are written with it

- **Asked:** the sums in column A of a document in another currency do not follow the footnote of `Model.xls` – `лв (валута|курс|фиксинг)`, for example `2000 (1000|2.00|1.95583)`.
- **Why it was so:** 1.2.0 could write it, but only for accounts marked as currency ones, and none is marked by default – an assumption of ours, and a wrong one.
- **Looked up:** the sample itself (rows 4, 5 and 20 multiply; row 4 has `304`, which is not a material account in its chart – so `::` is not needed against an ordinary account); the list of changes of Делта Pro: currency accounts in the import since 1.01.040, details in debit and credit – the `::` – since 1.01.083, nothing about rates in the version for the euro (1.01.087).
- **Built:** `CurrencyNotation`; `CurrencyRules.WrittenWith` (the account of the partner takes the currency of the document; a mark is an exception); a setting; „Във валута“ in how a document will be posted.
- **Found and fixed on the way:**
  - six fixed decimals were too few for large amounts and for currencies of small value → as many as give the amount back to the cent, at least five;
  - the euro of a foreign invoice are rounded, so the rate that comes out of them is never quite the official one – two different numbers would look like a difference of rates to Делта Pro → when they are by the official rate, the rate and the fixing are the same;
  - a document in several currencies had a currency on some of its amounts and not on others → in euro only, and it is said.
- **Verified:** §6.
- **Published:** tag `v1.2.1` on 2026-11-24, with the owner's permission. The code was pushed first, and the tag was set when it was green on GitHub (`150d098`).

### 2026-11-23 (6) — 1.2.0: currency, exchange rates, a database, clients

- **Asked:** converting currencies as a feature of its own, after the owner's Python script; a database beside the program; a starting date (empty = do nothing), by itself at the start or with the button; a column with the date of the rate that brings the rate by itself; the days there are rates for on the start window; silence when it works by itself; clients that need no ЕИК. On the way: everything is always in euro.
- **Found out first:**
  - The site shows its **last** table for any day it has none for, and says in the title which one it is. The script keeps whatever comes under the day it asked for, so a table that is late would stay as the one of the wrong day. Here the title decides.
  - AI Accounting converts by **dividing** by the units for one euro on the date of the document: every converted row of three real exports comes out so to the cent; multiplying by the reverse rate misses some of them.
  - In Делта Pro the notation `(currency|rate|fixing)` belongs to accounts of the type „Валутна“ only, each with its own currency (manual, and the chart of accounts in `Model.xls`). So it is written only for accounts the user marks.
- **Built – engine:** `Core/Exchange`; `CurrencyRules`; every `LedgerLine` in the currency of its row, with the euro of the file beside it; the date and the rate of a document (`DocField.RateDate`, `Rate`); currency accounts; an area „Валута“ among the checks, with three new ones.
- **Built – database:** `MicroinvestConvert.Data` with SQLite; the schema in steps that only add; a damaged file is put aside; the clients of 1.1 are taken over once.
- **Built – windows:** „Валутни курсове“, „Фирми“, the strip on the start window, the columns and the filter in the documents, the euro of a row, the currency in „Сметки“.
- **Found and fixed on the way:**
  - Dividing row by row left dust in the 26th decimal: it changed the order of two equal amounts and called a zero total negative → amounts are added up in their currency and divided once.
  - A site that goes down was asked dozens of times more before the download gave up.
  - A read-only database file passed for a writable one.
  - After a failed write every page that came after it tried again and waited.
  - Rates that arrived from the background took the selection away and would have ended what was being typed.
  - The strip with the days squeezed the places to drop a file in a low window → fewer last files are shown there.
  - A file opened together with the program took the place of the update from the starting date → what comes during a download waits for its turn.
  - A database that was only busy at the start was passed over for a new, empty one in the other place → the program says so and works without one until the next start.
  - What had been kept before a write failed, and rates whose note of the download could not be kept, were not used by the open files.
  - The first build on GitHub (`3893556`) was red: a download counted as over a moment before its note was kept, so on a slower machine a test took the database away meanwhile → it is over when the note is kept. In the program both happen on the window thread, so nothing could come between them there.
- **Verified:** §6.
- **Published:** tag `v1.2.0`, with the owner's permission. The code was pushed first, and the tag was set when it was green on GitHub (`c5c09ab`).

### 2026-11-23 (5) — This log

- **Asked:** a file in the spin-off that says explicitly what is going on in it.
- **Done:** this document; links to it from `README.md` and `CLAUDE.md`; the folder `private/` (ignored by git) for what cannot be public.
- **Checked:** the 134 names and 712 numbers (ЕИК, VAT and document numbers of seven or more characters) of all real samples, against every version of every file in the history of the repository (166). No name is there. Of the numbers, three only coincide with test values and one is the number of an invoice, without its zeros, used as an example. The amounts of the samples against the files as they are now: no two of one row anywhere, two single ones in tests.
- **Replaced** with invented values: that number and the two amounts. They stay in the history – bare numbers, with nothing to tell whose.

### 2026-11-23 (4) — 1.1.1: after an update the program says what is new

- **Asked:** a second, small version, so that the update can be tested.
- **Built:** `CHANGELOG.md` travels inside the program (`Updates/Changelog.cs`); `FinishPreviousInstall` returns the version it replaced; a green bar on the start window and „Какво е ново“ (`WhatsNewForm`) with the notes of every version since – also when some were skipped. Going back to a version is said too.
- **Verified:** 428 tests; the published 1.1.0 replaced by 1.1.1 and back with two real programs; from GitHub: a copy of the published 1.1.0 starts, offers 1.1.1, becomes byte for byte the published 1.1.1, keeps 1.1.0 and shows the notice.
- **Published:** tag `v1.1.1` (`b41f29c`), with the owner's permission.

### 2026-11-23 (3) — 1.1.0: foreign invoices, a window per module, checks

- **Asked:** the other default for VAT in the amounts and for purchases outside the ledger; the foreign module; a window per module, as in the owner's desktop converter; a separate window with tables of checks where more can be added; one button on the taskbar; dropping files; all this as a new version. Three points were asked back: which of the two other values (→ 3), protocol or invoice only (→ invoice only), whether to publish (→ 1.1.0 and 1.1.1).
- **Built – engine:** `OperationKind.Foreign`, `AiColumns` as one map per layout, `ReadForeignRow`, `ForeignRules`; `CheckCatalog` (the severity of a finding now comes from it), ticking off and switching off; new checks: a number that cannot be Bulgarian, a foreign supplier outside the ledger with 3, an unusual exchange rate, a foreign invoice that does not look like one; the two defaults, with old settings moved on.
- **Built – windows:** start window with cards, `ModuleForm`, `ChecksForm` with five pages (the former VAT and accounts windows became pages), `FileDrop`.
- **Found and fixed on the way:**
  - VAT split over the accounts could drift a cent from the VAT of the document when the file has three decimals → VAT is balanced first.
  - „Проверки“ opened straight on a page was empty – tabs report nothing before they have a window.
  - Minimising the program closed „Проверки“ (Windows hides owned windows, and that looked like leaving) – it closes only with „← Начало“.
  - „Проверки“ stayed on the desktop while the program was minimised: Windows hides one level of owned windows only → `AppForm` passes it on.
  - A setting changed in one module did not reach the others → `AppState.RaiseSettingsChanged`.
  - Before an update the question about unsaved corrections would have come twice.
  - A document taken out of the file still counted as a duplicate.
  - GitHub's first build failed (`6176f00`): its runner is administrator, so files are taken the older way, and the tests knew only the usual one. Both are tested now; a failed test is named in the annotations of the run, which can be read without signing in.
- **Verified:** §6. With the two settings turned back the new engine writes exactly what 1.0.0 wrote.
- **Published:** tag `v1.1.0` (`3799606`), with the owner's permission.

### 2026-11-23 (2) — Accounts as the file has them

- **Asked:** not to split 4111 into 411/1; to treat „/“ in the main account properly; to leave purchases outside the ledger as they were (1), because it could not be confirmed.
- **Changed** (`284eb48`): `AccountText`; the split and its setting are gone; the same account typed in two ways is one amount; what could mean two things is an error. A note that the protocol is not made for a purchase from abroad.
- **Corrected** (`0714c96`): `Deal_Type.md` said the note comes for every such purchase; it follows the country prefix of the VAT number only.
- **Verified:** on all samples only column B changed, and only by the split; every account equals the source.

### 2026-11-23 (1) — 1.0.0: purchases and sales

- **Asked:** the spin-off itself – a separate C# solution, on GitHub with an update, converting the AI Accounting purchases and sales, with `Deal_Type.md` in Bulgarian for an accountant and the rules of columns A–U (§4).
- **Built** (`bfd66a9`, `a905c2f`): the four projects; reading by position with both sales layouts; the rules with the VAT check; writing with read-back; the windows; settings per client; the update with kept versions; the build and release on GitHub; the documents.
- **Learned** from the vendor's sample and [manual](https://microinvest.net/Documents/1/manual_delta_pro.pdf): „Месец за експорт“ (P) decides in which month a document enters the VAT ledgers; VIES is active only for sales; S–AA are the protocol attached to the invoice, which Делта Pro turns into 453/1 – 453/2; foreign invoices there have N = 1; the fifteen nines are accepted as a number.
- **Found and fixed:** one cent of tolerance was too strict for exports with one row per invoice (→ 0.05 a document); windows laid out in code did not scale with the screen; numbers from real files in the first tests were replaced with invented ones before anything was pushed.
- **Verified:** amounts, VAT, deal types and VIES of 495 real documents recomputed by separate scripts with no difference; the layout equals the vendor's sample; the update rehearsed with two real programs.

---

## 6. How it was checked

| What | How | Result |
|---|---|---|
| Amounts, VAT, cash rows, cell formats, dates | a separate script reads the source and the written `.xls` and computes everything again | 1.1: 11 exports, 495 documents, 0 problems. 1.2.0: 773 documents, 0 problems. 1.4.0: 495 documents, 0 problems – O a number in General everywhere, every other cell text |
| Deal types and VIES | recomputed the same way | 1.1: 495, 0 different. 1.2.0: 773, 1 different – the row of zeros (§7). 1.4.0: 495, 0 different, VIES 1 for every purchase |
| Accounts | every account of column B against the source | 1.1: 495 documents and 35 cash rows, 0 wrong. 1.2.0: 773 and 43, 0 wrong |
| Foreign export | all 27 cells of every row recomputed | 16 of 16; of two more exports 24 of 28 the same, the other 4 differ only in E (§7) |
| **Exchange rates** | every number against the workbooks of the owner's script: 2026, 2025, parts of 2000, 2008 and 2009 | 22 024 numbers, 0 different |
| **Documents in another currency** | recomputed from the source with the rates of those workbooks – neither the code nor the database of the program | 49 in 7 exports: 9 by the official rate, 29 with the euro of the file, 10 in leva, 1 held back for its period; 0 different. In 1.2.1 also what is in the brackets: 36 rows, 6 of them payments, 0 different |
| **Nothing else changed in 1.2.0** | the rows of 21 exports before and after | 18 the same; 3 differ, as they should: 4 and 5 documents that waited for a rate are written, one export in leva is in euro |
| **Nothing else changed in 1.2.1** | 2 977 rows of all exports against 1.2.0, cell by cell | with „Само в евро“ 0 different; with the currency 63 cells, all in column A and only by the brackets |
| **The real program** | one `.exe`, without a date, with 01.01.2026, with no internet, with the site gone; started together with an export that has documents in pounds | the database is made beside it; 326 days in 6 seconds; nothing is said by itself; the documents become ready by themselves, then the rest of the days come |
| Nothing else changed in 1.1.0 | the new engine with the two old settings against the output of 1.0.0, cell by cell | 882 rows, 0 different |
| Layout and lists | against the vendor's `Model.xls` | 27 columns, 39 document types, 18 deal types, 4 VIES values the same |
| **The export of the rates** (1.2.2) | 84 days of a currency opened in Excel itself | dates and numbers, filters, no repair |
| **Client_1 against the manual import** (2026-12-02) | the rows of the CLI against the workbook the accountant imported by hand, document by document (`private/checks/client1_manual.py`) | 3 972 invoices: A, B, the VAT and the totals the same; E differs in 43 – the ЕИК without the country code – and D in 1, by a space at the end; besides that only the form: N as one value (В10), P, a zero courier, the order of the amounts in one document. Its 66 credit notes are not in it |
| **Nothing else changed** (2026-12-02) | the written files of all samples against 1.2.1, cell by cell, and every script of `private/checks` | 2 977 rows, 0 different |
| **Only column O changed in 1.4.0** (2026-12-09) | the written files of 14 samples against those of 2026-12-02, cell by cell; the accounts, the foreign exports, Client_1 against its manual import | 5 048 rows: 432 empty cells of O are 1, 4 168 texts of O are numbers, no other cell; the rest as before. The two scripts with exchange rates were not run this time |
| `Deal_Type.md` says what the program does | its tables and examples are read by tests | green |
| Windows | 114 tests operate them (107 in 1.3.0, 89 until 1.2.2); the real program with three files: 4 windows, 1 button on the taskbar, minimised and back whole, questions appear, exit code 0 | fine |
| Update | two real programs, forward and back; from GitHub 1.0.0 → 1.1.0 and 1.1.0 → 1.1.1; since 1.2.0 for every release the code of the version before it: offered, downloaded, checksum, installed over a copy of the published program | identical to the published programs |
| The public repository | names and numbers of all samples against its whole history, amounts against its files | §5 (5). 2026-12-02 also against the files of Client_1 and its manual import: after the fix of §8 what is left is chance – the tolerances of the program and an example of 1.0.0 – and the account pair `411-7021` of its defaults |

**Not checked:**

- **importing a file of 1.4.0 into Делта Pro** – VIES as a number, `2;4` in O, the accounts for a currency; of Client_1 neither, nor how Делта Pro takes VAT under deal type 1;
- dragging with a real mouse (what happens after the drop, and that every part of the windows takes drops, is tested);
- the real layout of a screen at 125–200% (checked with simulated scaling);
- more than three sales exports in the current layout (101 documents) and three foreign ones (44).

To check again after a change of the engine: `dotnet test`, then the scripts in `private/checks` over the samples (on the owner's computer) – since 2026-12-02 with Client_1 and its manual import.

---

## 7. Open

**For the accountant** – `Deal_Type.md`, above all:

1. В2 – may a VAT that fits no rate go to к. 12 and 13 as 4?
2. В10, В11, В23 – does Делта Pro take `2;2`, `2;4` and VAT after every account?
3. В12 – is a field for another „Месец за експорт“ needed, to postpone a tax credit?
4. В20 – which values make the protocol (Q–AA), if it is to be written?
5. В21 – are several partners with 999999999999999 kept apart?
6. В5 – is 3 right for a Bulgarian supplier outside the VAT ledger?
7. В24–В26 – the rate in column A, the date of the rate, the rate of a credit note.
8. В28 – which accounts documents in another currency are on: in Делта Pro a currency account is in one currency only. В29 – several amounts in a currency.
9. В30 – Client_1: deal type 1, as imported by hand, which keeps its sales out of the ledger, or 7; and its credit notes (ДФ3). Also: may E be the ЕИК without the country code where the manual import had `BG…`?

**For the owner:** a release of 1.4.0; whether „Сметки по валути“ should mark the rows in a currency other than euro (as built) or other than USD, as the request said; the import of a file of 1.4.0 into Делта Pro, above all of a document in another currency; what else „Проверки“ should check.

**Done in 1.4.0:** remembering the account of a partner for a currency – 4111 in GBP → 411/2 (offered since 1.2.0, В28), as „Сметки по валути“.

**Found in new real files, not changed** (the rules are not clear, or it is no part of what was asked):

- a row of zeros beside other rows is written as `0;0` with its own deal type;
- in „Чуждестранни“ the number of a foreign firm with letters in column J does not get into E; a number longer than fifteen nines is cut differently than it stands there.

**Planned by the owner:** other incoming Excel files – begun on 2026-12-02 with „Други формати“ and a ready setup for Client_1, the dynamic setup next; a mode for movements of money (N = 1); then the engine into the web edition.

**Possible next:** the protocol from the AI Accounting export „Протоколи“, joined by the number of the invoice (`Later.md`); quantities of materials; for „Други формати“ – the dynamic setup: the columns of a file chosen by the user and remembered, a deal type per amount, formats of разходи, choosing the client (`Later.md`).

**Known limits:** the program is not signed, so Windows asks at the first start; updates stop if the repository becomes private; corrections are lost when a file is closed unsaved; one file per module at a time; a foreign supplier in „Покупки“ is known only by the prefix of its VAT number or by a number that cannot be Bulgarian; exchange rates come from one site, and there are none for today until its table is out. Packages that NPOI brings along (ImageSharp, System.Security.Cryptography.Xml and Pkcs) have published advisories; .NET 9 is out of support since 10.11.2026. The settings of a client format are one for everybody who uses it; the exceptions of a client („Фирми“) reach the file of a format by the format's name, so a renamed format loses them; changed settings of a format read its files again and their corrections are lost (it is asked first).

---

## 8. Traps for whoever works here

- **A release reaches every installed program.** Ask the owner before every tag; prepare everything first.
- **Sample data:** nothing of it into tests, comments, documents or commit messages – numbers too. Nothing disappears from GitHub with a force-push.
- A `TabControl` reports no page until it has a window; a hidden owner makes `Visible` false; Windows hides owned windows one level deep. A grid on a page that is not shown took no selection in a test: show its page first.
- **Column O is a number** since 1.4.0: a script reading the `.xls` gets `1.0`, not `'1'` (`private/checks` were changed for it); `2;4` stays text.
- A control that is added to a shown window is not scaled – build all columns and controls at the start and show or hide them (see `AllChecksPage`).
- `Directory.Build.props`, `Deal_Type.md` (its version line) and `CHANGELOG.md` carry the version; tests compare all three.
- Settings may be read by an older version after going back: new values as text, never as new enum members.
- The runner of GitHub is administrator; a test must not depend on that.
- `Application.DoEvents` takes the synchronisation context of the window thread away: in a test an `await` then goes on elsewhere. Put it back after pumping (`CurrencyWindowTests.Pump`). In the program `Application.Run` keeps it.
- Message boxes block a test: `Dialogs.Instead` takes their place, per thread.
- `UpdateRehearsal` works with the real folder of kept versions – not on a computer whose owner has some there.
- SQLite begins a transaction in a read-only file without a word; only a write says it cannot be written.
- What passes here may fail on GitHub's slower machine. To see it here: two processor cores (`ProcessorAffinity = 3`) and a short sleep in `Database.Use` while the connection is open.
- The window tests need a screen that is not locked: otherwise GDI+ refuses to paint („A generic error occurred in GDI+“), every one waits for its minute and the run never ends. Is `LogonUI` running? Then only those without windows: `--filter "FullyQualifiedName!~WindowTests&FullyQualifiedName!~InteractionTests&FullyQualifiedName!~VisualTests"`. The program itself opens a file on a locked screen without an error (tried).
- Run the tests with nothing else running and nobody typing: a build or a publish beside them has made window tests wait for 60 seconds, and the test windows take the keyboard – on 2026-12-02 a „т“ typed meanwhile on the computer stood in an empty field before the test had typed anything.
- Windows PowerShell 5.1 writes a byte order mark with `-Encoding UTF8`; long scripts go to a file, not into a command line.
- `dotnet test` on the solution does not rebuild the Release build of the command line tool – build it before comparing outputs.
- **Invented means invented.** A number that is typical of a client's file – a fee, a rounding case found in it – is a copy of it. On 2026-12-02 the sweep of `private/checks` found four such lines in new tests before they were committed; read its whole output.
- Every path that corrects a document calls `EditHistory.Begin` before the change and `WorkView.Edited` after it (the grids through `BeforeEdit`, the pages of „Проверки“ through `ICheckHost.Begin`). Without Begin the change cannot be undone; a commit counts only for the documents that were begun.
- A message in a test: `Dialogs.Instead` answers with the last button, `Dialogs.Press` with another one, by index. A modal window: `WhenOpen<T>` operates it once it is shown.
- The settings of a client format are JSON in the database (`format.<Id>`) and read leniently: a name this version does not know falls back to its default. `settings.json` is not so lenient – see the trap about settings above.
