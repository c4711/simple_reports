# SimpleReports – Sample Application „Krümel & Kringel“ (order processing)

Status: **Draft v0.4** (2026-11-30) · Changes from v0.3: built as WP19; what differs from the plan is in §14. · Changes from v0.2: all questions BK-Q01 … BK-Q14 decided; the document follows the decisions: German UI with the labels in §8.4 (BK-Q04), invented customer names (§10.1, BK-Q10), „Drucken …“ with the print dialog (BK-R22, BK-Q11), the lock file (BK-R35, BK-Q12), the work packages WP19 and WP20 in the implementation plan (BK-Q14); the in-memory and CSV providers are spec Q41 (package `SimpleReports.Data.InMemory`). · Changes from v0.1: BK-Q01 decided (a); BK-Q02 recommends the engine's CSV data provider (B3), §1, §9.3, §11 (T-BK-10), §12 BK-Q14 and §13 follow. · Based on: [feature_description.md](feature_description.md) v1.13, [architecture.md](architecture.md) v1.15, [implementation_plan.md](implementation_plan.md) v0.2

**Written for:** the owner and Claude Code. It specifies a sample application that shows how a C# desktop application uses SimpleReports: what it does (§2–§7), how it looks (§8), how it is built (§9), its sample data (§10) and tests (§11). Open questions with options and a recommendation each are in §12; the rest of this document follows the recommendations until the owner decides otherwise.

Requirement IDs `BK-Rnn` are never renumbered or reused; questions are `BK-Qnn`.

---

## 1. Purpose

The sample is the order processing of a small store for **muffins, cupcakes and donuts**, „Krümel & Kringel“ (fictional). It keeps its master data and orders in **CSV files**, takes an order through a short workflow and prints the **invoice** at the end. A **daily revenue overview** summarises the invoices of one day.

It serves three purposes:

1. **Show the host API in a real application:** load a `.report.xml`, supply data that the application holds itself (no database), set parameters and culture, render to PDF, preview and print.
2. **Exercise report features with readable data:** groups, sums, running totals with conditions (VAT per rate), parameters, a subreport, images, `PageNofM`, German number and date formats.
3. **Be the first consumer of the CSV data provider** (backlog [B3](backlog.md#b3--additional-data-providers-postgresql-odbc-in-memory-data), its open question 1, BK-Q02): the reports read the CSV files as they would read SQL Server. Later a candidate for the e-invoice items B1/B2.

### 1.1 Non-goals

- Not a real bakery or ERP system: no stock, production planning, purchasing, cash register, accounting export or user management.
- No database; CSV files only. No multi-user operation (BK-Q12).
- No legal advice: the invoice contains the usual German invoice fields (§7.1), but the sample makes no claim of legal compliance; no e-invoice (B1/B2) in the first version.
- No localisation framework: the user interface and the reports are German only (BK-Q04); this document stays English.

---

## 2. Users and scenario

One person in the store's office (owner or staff) at a Windows 11 PC. Customers order by phone or mail, mostly for meetings and celebrations; the person enters the order, confirms it, hands over or delivers the goods, prints the invoice and records the payment when it arrives. At the end of the day they print the daily revenue overview.

The customers are invented private persons (§10.1, BK-Q10).

UI labels are given in English in this document; the German texts the user sees are listed in §8.4.

---

## 3. Functional requirements

### 3.1 Master data

| ID | Requirement |
|---|---|
| BK-R01 | The application keeps three kinds of master data, each in its own CSV file (§6): **customers**, **products**, **payment terms**. |
| BK-R02 | Each kind has a page with a searchable list and an editor for the selected record: create, change, deactivate, delete. |
| BK-R03 | Keys are entered once and cannot be changed afterwards: customer number (proposed as the next free number), product number, payment term code. |
| BK-R04 | A record that is referenced by an order cannot be deleted, only **deactivated**. Deactivated records stay visible in old orders and invoices, cannot be chosen for new orders, and are hidden in the lists unless „Show inactive“ is on. |
| BK-R05 | Validation happens in the editor, next to the field, before saving: required fields, number formats, price ≥ 0, VAT rate one of the configured rates (7 %, 19 %), payment days ≥ 0, discount days ≤ net days, a known payment term on a customer. A record with an error cannot be saved. |
| BK-R06 | Changes to master data never change existing orders or invoices: an order line copies name, unit, price and VAT rate of the product when it is added; an order copies the payment term when it is confirmed; an invoice keeps a copy of the customer's address (§6.2). |
| BK-R07 | Unsaved changes are kept when the user switches pages inside the editor's page; leaving the page or closing the window with unsaved changes asks „Save / Discard / Cancel“. |

### 3.2 Orders and workflow

| ID | Requirement |
|---|---|
| BK-R10 | An order has a number (`A-2026-00001`, per year, BK-Q07), a customer, an order date, a delivery date, a payment term (default: the customer's), an optional note and one or more lines (product, quantity, unit price, VAT rate). |
| BK-R11 | The order runs through the states of §5. Each state allows only the actions listed there; the order page shows the current state, the steps already done and one **primary action** for the next step. |
| BK-R12 | Lines can be added, changed and removed only in the state **Draft**. Quantity is a whole number 1 … 999. The unit price is taken from the product and can be overwritten in Draft (e.g. a discount), which the line shows. |
| BK-R13 | The order page shows the totals live: net per VAT rate, VAT per rate, gross total (§7.3). |
| BK-R14 | **Create invoice** (from state Ready) assigns the next invoice number, fixes invoice date and due date, stores the invoice (§6.2), renders the invoice PDF into the archive folder and opens the preview. It asks for confirmation first, because the number cannot be taken back. |
| BK-R15 | An invoiced order is read-only. Printing it again prints the **archived PDF** unchanged (BK-Q07). |
| BK-R16 | **Record payment** (from state Invoiced) stores the payment date (default today) and sets the state Paid. |
| BK-R17 | **Cancel** is possible in Draft, Confirmed and Ready, asks for confirmation and keeps the order with the state Cancelled. Invoices are never cancelled in the sample (no credit notes, §1.1). |
| BK-R18 | The orders page lists orders with filter by state (All, Open = Draft/Confirmed/Ready, Invoiced, Paid, Cancelled), by delivery date and by text (number, customer). |

### 3.3 Reports

| ID | Requirement |
|---|---|
| BK-R20 | **Invoice** (`invoice.report.xml`, §7.1): one invoice per run, culture de-DE, A4 portrait. |
| BK-R21 | **Daily revenue** (`daily_revenue.report.xml`, §7.2): all invoices with a given invoice date; parameter `Day`, default today. |
| BK-R22 | Each report can be shown in a **preview** (zoom, pages, print, save as PDF), **printed**, or **saved as PDF** to a file the user chooses. „Print“ prints without a dialog to the printer of the settings (default: the Windows default printer), and so does the preview's print button; „Print …“ opens the Windows print dialog for another printer or more copies (BK-Q11). |
| BK-R23 | Report errors (`ReportException`) are shown in an info bar on the page with the diagnostic codes and messages; the application does not crash and shows no message boxes. |
| BK-R24 | The report files lie next to the program (`Reports\`) and are loaded at each run, so that a changed report is used without restarting the application. |

### 3.4 Application

| ID | Requirement |
|---|---|
| BK-R30 | The data folder is chosen in the settings. At first start the application copies the sample data (§10) from `SampleData\` next to the program into `%LOCALAPPDATA%\SimpleReports.Bakery\data` and uses it (BK-Q12). |
| BK-R31 | **Reset sample data** (settings) replaces the data folder's content with the sample data after a confirmation. |
| BK-R32 | The store's own data for the letterhead (name, address, tax number, VAT ID, bank, logo) is edited in the settings and stored in `company.json` in the data folder. |
| BK-R33 | Every write is atomic (temporary file, then replace) and the previous version of each CSV file is kept as `<name>.bak`. A file that cannot be read shows an error bar that names the file and the line, and the application opens in a read-only mode. |
| BK-R34 | The window follows the Windows theme (light or dark) and has the look of §8. |
| BK-R35 | One user at a time (BK-Q12): the application holds a lock file (`.lock`, with machine, user and start time) in the data folder while it runs. A second instance, on the same or another PC, opens the data **read-only** and says who holds the lock; a lock left by a crashed instance (its process no longer runs on this machine) is taken over. |

---

## 4. Use cases (summary)

1. **Enter an order:** Orders → New order → choose customer (search by name or number) → delivery date → add lines (search product, quantity) → Save. State: Draft.
2. **Confirm:** Confirm order → the payment term is fixed, lines are locked. State: Confirmed.
3. **Bake and hand over:** Mark as ready (goods packed, picked up or delivered). State: Ready.
4. **Invoice:** Create invoice … → confirmation dialog shows number and total → invoice stored, PDF archived, preview opens → print. State: Invoiced.
5. **Payment:** Record payment → date. State: Paid.
6. **End of day:** Reports → Daily revenue → day → Preview or Print.
7. **Maintain master data:** Customers / Products / Payment terms → select → edit → Save.

---

## 5. Order workflow

```
             Confirm            Mark as ready        Create invoice …       Record payment
  ┌───────┐ ─────────► ┌───────────┐ ─────────► ┌───────┐ ─────────► ┌──────────┐ ─────────► ┌──────┐
  │ Draft │            │ Confirmed │            │ Ready │            │ Invoiced │            │ Paid │
  └───────┘ ◄───────── └───────────┘            └───────┘            └──────────┘            └──────┘
      │      Back to draft    │                     │
      └──────────┬────────────┴─────────────────────┘
                 ▼ Cancel …
           ┌───────────┐
           │ Cancelled │
           └───────────┘
```

| State | Editable | Actions | Check before the action |
|---|---|---|---|
| Draft | header and lines | Save, Confirm, Cancel …, Delete … | Confirm: at least one line, customer and payment term active |
| Confirmed | delivery date, note | Mark as ready, Back to draft, Cancel … | – |
| Ready | note | Create invoice …, Cancel … | – |
| Invoiced | – | Print invoice, Record payment | – |
| Paid | – | Print invoice | – |
| Cancelled | – | – | – |

Only a Draft that has never been confirmed can be **deleted**; every other order stays for the record. Each state change stores the time stamp (`confirmed_at`, `ready_at`, `invoiced_at`, `paid_at`, `cancelled_at`).

---

## 6. Data

### 6.1 Files and format

All files lie in the data folder (BK-R30). Format (BK-Q05): RFC 4180 CSV, comma separator, header line, **UTF-8 with BOM**, decimal point `.`, dates `yyyy-MM-dd`, time stamps `yyyy-MM-ddTHH:mm:ss` (local time), booleans `true`/`false`. The application writes the columns in the order below and keeps unknown columns it reads (so a hand-added column survives a save).

| File | Content | Key |
|---|---|---|
| `customers.csv` | customers | `customer_no` |
| `products.csv` | products | `product_no` |
| `payment_terms.csv` | payment terms | `code` |
| `orders.csv` | order headers | `order_no` |
| `order_lines.csv` | order lines | `order_no`, `line_no` |
| `invoices.csv` | invoice headers with copies of the address and terms | `invoice_no` |
| `company.json` | letterhead data, number counters, logo file name | – |
| `invoices\RE-2026-00001.pdf` | archived invoice PDFs | – |

### 6.2 Columns

**customers.csv** – `customer_no` (int), `name`, `street`, `postal_code`, `city`, `country` (ISO 3166 alpha-2), `email`, `phone`, `payment_term` (→ payment_terms.code), `active`, `note`.

**products.csv** – `product_no` (int), `name`, `category` (Muffin, Cupcake, Donut, Box, Zubehör), `unit` (Stück, Box, Packung), `unit_price` (net, 2 decimals, BK-Q06), `vat_rate` (7 or 19), `active`, `description`.

**payment_terms.csv** – `code`, `description` (printed on the invoice), `net_days`, `discount_percent`, `discount_days`, `active`.

**orders.csv** – `order_no`, `customer_no`, `order_date`, `delivery_date`, `payment_term`, `state` (Draft, Confirmed, Ready, Invoiced, Paid, Cancelled), `note`, `invoice_no`, `created_at`, `confirmed_at`, `ready_at`, `invoiced_at`, `paid_at`, `cancelled_at`, `payment_date`.

**order_lines.csv** – `order_no`, `line_no`, `product_no`, `name`, `unit`, `quantity`, `unit_price`, `vat_rate`, `price_overridden` (copies of the product at the time the line was added, BK-R06).

**invoices.csv** – `invoice_no`, `order_no`, `invoice_date`, `delivery_date` (= date of supply), `due_date`, `discount_date`, `customer_no`, `name`, `street`, `postal_code`, `city`, `country`, `payment_term_text`, `discount_percent`, `net_total`, `vat_total`, `gross_total`, `pdf_file`. The totals are stored for the order list and checked against the lines when the invoice is reprinted from data (tests only).

### 6.3 Number counters

`company.json` holds the next order number and the next invoice number per year. A number is taken only when the order is first saved or the invoice is created, and is written in the same atomic save as the record that uses it. Invoice numbers have no gaps.

---

## 7. Reports

Both reports are ordinary `.report.xml` files (XSD v1), validated by `sr validate` in the build. Culture **de-DE** (BK-Q04), font Arial (Liberation Sans in CI), A4 portrait.

### 7.1 Invoice

```
┌────────────────────────────────────────────────────────────────────────┐
│ [Logo]                                   Krümel & Kringel GmbH         │  page header
│                                          Puderzuckerweg 1, 10115 Berlin│  (letterhead from
│ Krümel & Kringel GmbH · Puderzuckerweg 1 · 10115 Berlin  (sender line) │   parameters)
│ Theresa Wendlinger                         Rechnung RE-2026-00042      │
│ Schokoladenallee 11                        Rechnungsdatum 24.11.2026   │  report header
│ 80331 München                              Lieferdatum    24.11.2026   │
│                                            Kunden-Nr.     10014        │
│                                            Auftrag        A-2026-00057 │
│ Pos  Art.-Nr.  Bezeichnung             Menge  Einheit  Einzelpreis  USt  Betrag │  page header (cols)
│  1   1202      Red-Velvet-Cupcake         12  Stück        3,60 €    7 %  43,20 € │  details
│  2   1403      Donut-Dutzend               2  Box         19,90 €    7 %  39,80 € │
│  3   1901      Geschenkbox mit Schleife    3  Stück        2,50 €   19 %   7,50 € │
│                                                     Summe netto        90,50 €    │  report footer
│                                     zzgl. 7 % USt auf 83,00 €           5,81 €    │  (running totals
│                                     zzgl. 19 % USt auf 7,50 €           1,43 €    │   with conditions;
│                                                     Rechnungsbetrag    97,74 €    │   a rate line is
│ Zahlbar innerhalb von 30 Tagen ohne Abzug, fällig am 24.12.2026.                  │   suppressed when 0)
│ Bankverbindung … · Steuernummer … · USt-IdNr. …          Seite 1 von 1           │  page footer
└────────────────────────────────────────────────────────────────────────┘
```

- **Data:** one flat row per invoice line, columns `inv.*` (header copy from `invoices.csv`) and `line.*` (from `order_lines.csv`), sorted by `line.line_no`. Letterhead fields and the payment text come as **parameters** (`CompanyName`, `CompanyAddress`, `BankLine`, `TaxLine`, `PaymentText`), the logo as an image file from the data folder.
- **Contents** (the usual German invoice fields, §14 (4) UStG, without claim of compliance): supplier name and address, recipient name and address, tax number or VAT ID, invoice date, invoice number, date of supply, quantity and name of each item, net amount per VAT rate, the rate and the tax per rate, gross total, payment and discount terms.
- **Discount line** when the payment term has a discount: „Bei Zahlung bis 04.12.2026 abzüglich 2 % Skonto (1,95 €): 95,79 €.“ computed by the application (§7.3) and passed in `PaymentText`.
- **Multi-page:** column headings repeat in the page header from page 2, the address block only on page 1; „Seite N von M“ in the page footer; „Übertrag“ (carried-forward subtotal) at the bottom of every page but the last (running total in the page footer, suppressed on the last page).

### 7.2 Daily revenue

```
Tagesumsatz Dienstag, 24.11.2026                         Krümel & Kringel GmbH
─────────────────────────────────────────────────────────────────────────────
Nach Kategorie und Artikel                       Menge      netto     USt
Muffin                                                                         group 1 header
   1101  Blaubeer-Muffin                            18     39,60 €   2,77 €    group 2 footer
   1103  Double-Chocolate-Muffin                     6     15,00 €   1,05 €    (details suppressed)
   Summe Muffin                                     24     54,60 €   3,82 €    group 1 footer
Cupcake …
─────────────────────────────────────────────────────────────────────────────
Summe netto 7 %   412,30 €    USt 7 %   28,86 €
Summe netto 19 %   21,50 €    USt 19 %   4,09 €
Umsatz brutto                                                     466,75 €     report footer
Rechnungen des Tages                                                           subreport (unlinked)
RE-2026-00040  Olga Steinhauer   LS      netto 120,00 €   brutto 128,40 €   bezahlt
RE-2026-00041  Johanna Kettler   N14     …
Anzahl Rechnungen: 7                                       Seite 1 von 1
```

- **Revenue basis:** invoices with `invoice_date` = `Day` (BK-Q09). Cancelled orders have no invoice and are not counted.
- **Main report:** one row per invoice line of the day; group 1 on `category`, group 2 on `product_no`; sums of quantity, net and VAT in the group footers; totals per VAT rate in the report footer.
- **Subreport** „Rechnungen des Tages“ in the report footer: one row per invoice of the day (number, customer, payment term, net, gross, paid yes/no), count in its report footer.
- **Empty day:** the report prints the title and „Keine Rechnungen an diesem Tag.“ (suppressed sections plus a conditional text).

### 7.3 Calculation rules

- Line amount = quantity × unit price, rounded to cents.
- Net per VAT rate = sum of the line amounts with that rate; VAT per rate = net per rate × rate / 100, rounded to cents **once per rate** (not per line).
- Gross = sum of net per rate + sum of VAT per rate.
- Rounding: commercial (half away from zero, `MidpointRounding.AwayFromZero`) on `decimal`.
- Due date = invoice date + `net_days`; discount date = invoice date + `discount_days`; discount amount = gross × `discount_percent` / 100, rounded to cents.
- The application computes the totals for the order page and `invoices.csv`; the reports compute their own sums from the lines. A test checks that both agree (§11).

---

## 8. User interface

### 8.1 Look

A Windows 11 system-app look, the same style as the owner's other WPF tools:

- **WPF + WPF-UI** (`lepoco/wpfui` 4.2.0, MIT): `FluentWindow` with the content extended into the title bar, `TitleBar`, round corners, no backdrop (`WindowBackdropType="None"`), font Segoe UI, window 1100 × 760, minimum 820 × 560, centred on the screen.
- A **band** below the title bar, always visible, in the accent colour with white text and an icon: „Beispieldaten – <data folder>“; red when the data is read-only (BK-R33, BK-R35), with the reason.
- **Left navigation** (`NavigationView`, pane 220 px, no back button, no pane toggle): Overview, Orders, Customers, Products, Payment terms, Reports; Settings at the bottom (German labels in §8.4).
- **Pages:** a `ScrollViewer` with content margins 32/24/32/32, maximum width 1000 px (lists 1200 px); the page title 28 pt SemiBold on the left, page actions (`ui:Button` with a Fluent icon) on the right of the same row; section headings 20 pt SemiBold; content in `ui:Card`s with padding 20/16.
- **Messages:** errors, warnings and hints as **info bars** at the top of the page (title, text, an action button). **No message boxes.** A `ContentDialog` only before an action that cannot be undone or loses data (create invoice, cancel order, delete, discard changes, reset sample data).
- Light and dark follow the Windows theme; every control has an `AutomationProperties.AutomationId` for UI tests.

### 8.2 Pages

| Page | Content |
|---|---|
| **Overview** | Cards: „Today“ (orders to deliver today, open orders per state, invoices and revenue of today with a button „Daily revenue“), „Waiting for payment“ (invoiced and overdue, with the due date), „Recently changed“ (last 5 orders). Each entry opens the order. |
| **Orders** | Filter segment (All · Open · Invoiced · Paid · Cancelled), date range for the delivery date, search box; list (number, delivery date, customer, state as a coloured badge, gross); „New order“. |
| **Order** | Header card (customer with search, dates, payment term, note); stepper Draft → Confirmed → Ready → Invoiced → Paid with the current state highlighted; lines as an editable grid (product search, quantity, unit, unit price, VAT, amount); totals card; the primary action of the state as an accent button, the others as secondary buttons; for invoiced orders „Show invoice“ and „Print invoice“. |
| **Customers** | Master–detail: list on the left (number, name, city; search; „Show inactive“), editor card on the right (fields of §6.2, payment term as a combo box), Save / Discard / Deactivate / Delete. |
| **Products** | As Customers; list grouped by category; price and VAT rate as right-aligned numbers in de-DE format. |
| **Payment terms** | As Customers; a preview line shows the text as it will appear on an invoice dated today. |
| **Reports** | Card „Invoice“ (invoice search, Preview, Print, Print …, Save PDF); card „Daily revenue“ (date picker, Preview, Print, Print …, Save PDF). |
| **Settings** | Data folder (choose, open in Explorer), company data and logo, printer for „Print“ (Windows default printer or a named one, checked with `IsValid`), next numbers (read-only), holder of the lock (BK-R35), „Reset sample data …“, version of the application and of SimpleReports. |

Keyboard: Ctrl+N new record or order, Ctrl+S save, Ctrl+F search, Ctrl+P „Print“ and Ctrl+Shift+P „Print …“ on the order and report pages, Esc closes a dialog without changes.

### 8.3 Order page (sketch)

```
┌ Krümel & Kringel – Aufträge ─────────────────────────────────────────── _ □ x ┐
│ ⚗ Beispieldaten – C:\Users\…\SimpleReports.Bakery\data                          │
├────────────────┬────────────────────────────────────────────────────────────────┤
│ ⌂ Übersicht    │ Auftrag A-2026-00057        [Zurück zum Entwurf] [Stornieren …] │
│ ▤ Aufträge     │                                     [■ Als fertig melden]      │
│ 👥 Kunden      │  ● Entwurf ── ● Bestätigt ── ○ Fertig ── ○ Berechnet ── ○ Bezahlt│
│ 🧁 Artikel     │ ┌ Auftrag ───────────────────────────────────────────────────┐ │
│ € Zahlungsbed. │ │ Kunde  10014 Theresa Wendlinger, München  Zahlungsbed. N30 │ │
│ 📄 Berichte    │ │ Bestellt  23.11.2026   Lieferung  24.11.2026   Notiz  …     │ │
│                │ └────────────────────────────────────────────────────────────┘ │
│                │ ┌ Positionen ────────────────────────────────────────────────┐ │
│                │ │ #  Art.  Bezeichnung          Menge Einheit Preis USt Betrag│ │
│                │ │ 1  1202  Red-Velvet-Cupcake      12  Stück  3,60   7 %  43,20 │ │
│                │ │ 2  1403  Donut-Dutzend            2  Box   19,90   7 %  39,80 │ │
│                │ │ 3  1901  Geschenkbox mit Schleife 3  Stück  2,50  19 %   7,50 │ │
│                │ └────────────────────────────────────────────────────────────┘ │
│ ⚙ Einstellungen│                    Netto 90,50 €  USt 7,24 €  Brutto 97,74 € │
└────────────────┴────────────────────────────────────────────────────────────────┘
```

### 8.4 Language of the user interface

All texts the user sees are German (BK-Q04): labels, info bars, dialogs, validation messages, the band. They are written directly in the XAML and the view models; there are no resource files (§1.1). Code identifiers, comments and the CSV codes (for example the `state` values `Draft` … `Cancelled`) stay English, like the rest of the repository. Diagnostics of the engine are shown with their code and their English message under a German title („Bericht konnte nicht erstellt werden“), as spec §5.1 expects of hosts.

| English term in this document | German label |
|---|---|
| Overview · Orders · Order · Customers · Products · Payment terms · Reports · Settings | Übersicht · Aufträge · Auftrag · Kunden · Artikel · Zahlungsbedingungen · Berichte · Einstellungen |
| Draft · Confirmed · Ready · Invoiced · Paid · Cancelled (states) | Entwurf · Bestätigt · Fertig · Berechnet · Bezahlt · Storniert |
| New order · Confirm order · Back to draft · Mark as ready · Create invoice … · Record payment · Cancel … (an order) | Neuer Auftrag · Auftrag bestätigen · Zurück zum Entwurf · Als fertig melden · Rechnung erstellen … · Zahlung erfassen · Stornieren … |
| Save · Discard · Cancel (a dialog) · Delete … · Deactivate · Show inactive | Speichern · Verwerfen · Abbrechen · Löschen … · Deaktivieren · Inaktive anzeigen |
| Preview · Print · Print … · Save PDF · Show invoice · Print invoice | Vorschau · Drucken · Drucken … · Als PDF speichern · Rechnung anzeigen · Rechnung drucken |
| Invoice · Daily revenue | Rechnung · Tagesumsatz |
| Today · Waiting for payment · Recently changed (overview cards) | Heute · Offene Zahlungen · Zuletzt geändert |
| Lines · Customer · Delivery · Note · Net · VAT · Gross | Positionen · Kunde · Lieferung · Notiz · Netto · USt · Brutto |
| Reset sample data … · Sample data (band) | Beispieldaten zurücksetzen … · Beispieldaten |
| Open (order filter) · All | Offen · Alle |

---

## 9. Architecture

### 9.1 Projects

| Project | Target | Content |
|---|---|---|
| `samples/Bakery/Bakery.Core` | `net10.0-windows` (the facade is, §14) | Domain (customer, product, payment term, order, invoice), workflow rules (§5), calculation (§7.3), CSV store (§6), number counters, lock file (BK-R35), report service (creates the CSV provider, sets the record selection and the parameters, renders; §9.3). No UI, no clock: time comes in through an `IClock`. |
| `samples/Bakery/Bakery.App` | `net10.0-windows10.0.19041.0` (BK-Q03, §14) | WPF + WPF-UI shell and pages, view models (CommunityToolkit.Mvvm, BK-Q13), dialogs, preview and printing through `SimpleReports.WinForms` (WP10). Output `Bakery.exe`; `Reports\` and `SampleData\` are copied next to it. |
| `tests/Bakery.Tests` | as Bakery.App | xUnit tests of §11. |

The projects are part of `SimpleReports.sln` in a solution folder `samples` and reference the SimpleReports projects directly (not the packages), so the sample always builds against the current engine. `build.ps1` builds and tests them like the other projects. Package versions go into `Directory.Packages.props` under a new label „Samples“ (WPF-UI, CommunityToolkit.Mvvm). The banned-API list does not apply: the sample is a host, above the facade.

### 9.2 Data access

The store reads all CSV files at start into memory (a few hundred rows) and writes a whole file on each save (BK-R33). Reading and writing go through one `CsvTable` class with the format of §6.1; the domain works on typed records.

### 9.3 Reports

The reports read the CSV files through the engine's **CSV data provider** (BK-Q02 b, backlog B3), as a host reads SQL Server:

```csharp
var engine = new ReportEngine(new CsvDataProvider(dataFolder));   // one instance, kept by the app
Report report = engine.Load(Path.Combine(reportsFolder, "invoice.report.xml"));
report.RecordSelection = "{inv.invoice_no} = \"RE-2026-00042\"";
```

- The reports declare the real tables of §6.2 and their links in `<Data>`: the invoice reads `invoices` (alias `inv`) and `order_lines` (alias `line`, linked by `order_no`); the daily revenue reads `invoices`, `order_lines` and `products` (for the category), its subreport reads `invoices` and `orders` (payment state).
- The application does no joins and builds no report rows; the report service only chooses the report, sets the record selection and the parameters, and renders.
- The app's atomic writes (BK-R33) replace a file in one step, so the provider never reads a half-written file; it reads a file again when its time stamp changes.
- Because the report files contain no CSV specifics, the tests also run them against a SQL Server copy of the same data (T-BK-10).

Parameters: `Day` (daily revenue), the letterhead and payment texts (invoice). Culture de-DE, `Now` from the clock. Output: `RenderPdf` for the archive and „Save PDF“, `ShowPreview()` and `Print(printerName)` from WP10.

---

## 10. Sample data

The master data is in [`samples/Bakery/data/`](../samples/Bakery/data/) and is copied to `SampleData\` at build time.

### 10.1 Customers (`customers.csv`, 23 rows)

Invented private persons with German names of several generations, women and men (BK-Q10: no real persons). Customer numbers 10001 … 10023; a few customers have a delivery or invoice note in the column `note`, the others leave it empty (null in the reports).

| No | Name | City | Terms |
|---|---|---|---|
| 10001 | Friedrich Hagedorn | München | N30 |
| 10002 | Margarete Ebbinghaus | Köln | N14 |
| 10003 | Heinrich Stellmacher | Frankfurt am Main | SOFORT |
| 10004 | Ruth Dahlmann | Hamburg | N14 |
| 10005 | Konrad Schmiedel | Berlin | BAR |
| 10006 | Franziska Straub | München | S2N30 |
| 10007 | Albert Mühlhaus | Köln | N30 |
| 10008 | Karla Schirmer | Hamburg | N14 |
| 10009 | Hermann Seidenfaden | Hamburg | LS |
| 10010 | Johanna Kettler | Frankfurt am Main | N14 |
| 10011 | Walter Brinkhoff | Frankfurt am Main | SOFORT |
| 10012 | Ingrid Lohmeyer | Berlin | BAR |
| 10013 | Gerd Sandvoss | Hamburg | S2N30 |
| 10014 | Theresa Wendlinger | München | N30 |
| 10015 | Otto Ruppelt | Köln | SOFORT |
| 10016 | Hannelore Brömmel | Frankfurt am Main | LS |
| 10017 | Peter Kranichfeld | Berlin | N14 |
| 10018 | Waltraud Schöning | Berlin | S2N30 |
| 10019 | Paul Rautenberg | Berlin | N30 |
| 10020 | Olga Steinhauer | Hamburg | LS |
| 10021 | Christian Lohberg | Köln | SOFORT |
| 10022 | Jana Dreesen | Frankfurt am Main | N14 |
| 10023 | Lukas Hollmann | Berlin | N30 |

Rules for the invented data, so that no row looks like a real person's contact data:

- **Names** are common German first and last names, combined freely; none is meant to point to a real person.
- **Streets** are bakery words that do not exist as addresses (Puderzuckerweg, Glasurgasse, Streuselstraße, …); postal codes are real codes of the city centre.
- **E-mail** addresses use the reserved domain `example.com` (RFC 2606).
- **Phone** numbers come from the ranges the Bundesnetzagentur reserves for film and TV (030 23125, 040 66969, 069 90009, 089 99998, 0221 4710); the cities were chosen to match them.
- The payment terms are spread so that every term occurs.

### 10.2 Products (`products.csv`, 32 rows)

| Range | Category | Items | Net price | VAT |
|---|---|---|---|---|
| 1101–1108 | Muffin | Blaubeer, Schoko, Double-Chocolate, Apfel-Zimt, Bananen-Walnuss, Zitronen-Mohn, Himbeer-White-Chocolate, vegan Schoko | 2,20 – 2,70 € | 7 % |
| 1201–1208 | Cupcake | Vanille, Red Velvet, Schoko-Erdnuss, Erdbeer-Sahne, Salted Caramel, Zitronen-Baiser, Karotte, Matcha | 3,20 – 3,80 € | 7 % |
| 1301–1308 | Donut | Klassik Zucker, Schoko-Glasur, Pink Streusel, Vanillecreme, Himbeere, Boston Cream, Zimt-Zucker, Ahorn-Pekannuss | 1,60 – 2,60 € | 7 % |
| 1401–1404 | Box | Muffin-Box 6, Cupcake-Box 6, Donut-Dutzend, Party-Mix 24 | 12,90 – 49,00 € | 7 % |
| 1901–1904 | Zubehör | Geschenkbox, Geburtstagskerzen, Grußkarte, Cupcake-Etagere (Leihgebühr, **inactive**) | 1,50 – 8,00 € | 19 % |

Baked goods sold to take away carry the reduced rate of 7 %; the non-food accessories carry 19 %, so every invoice with an accessory shows both rates. One product is inactive, to show BK-R04.

### 10.3 Payment terms (`payment_terms.csv`, 6 rows)

| Code | Text on the invoice | Net days | Discount |
|---|---|---|---|
| SOFORT | Zahlbar sofort ohne Abzug | 0 | – |
| BAR | Barzahlung bei Abholung | 0 | – |
| N14 | Zahlbar innerhalb von 14 Tagen ohne Abzug | 14 | – |
| N30 | Zahlbar innerhalb von 30 Tagen ohne Abzug | 30 | – |
| S2N30 | Innerhalb von 10 Tagen 2 % Skonto, 30 Tage netto | 30 | 2 % in 10 days |
| LS | Der Betrag wird per SEPA-Lastschrift eingezogen | 5 | – |

### 10.4 Orders and the store

- **Orders:** a deterministic generator in `Bakery.Core` (fixed seed, used by „Reset sample data“ and by the tests) creates about 60 orders over the 10 working days before the reset date: every state, every customer at least once, between 1 and 8 lines, some lines with an overwritten price, about 5 invoices per day, two invoices longer than one page, one day without invoices. The generated files are not checked in.
- **Store** (`company.json`): Krümel & Kringel GmbH, Puderzuckerweg 1, 10115 Berlin; tax number and VAT ID visibly fictional (`DE000000000`); bank line with the example IBAN of the German banking industry; a simple logo (PNG, drawn by a script in `tools/`, no third-party artwork).

---

## 11. Tests

| ID | Test | Level |
|---|---|---|
| T-BK-01 | CSV round trip: read the sample files, write them, byte-identical; quotes, commas, umlauts, unknown columns, BOM | unit |
| T-BK-02 | Workflow: every allowed and every refused transition of §5; deletion only of a never-confirmed draft | unit |
| T-BK-03 | Calculation §7.3: rounding per rate, mixed rates, discount, due dates over month and year ends | unit |
| T-BK-04 | Numbers: no gaps, year change, counter and record written in one save; a failed save takes no number | unit |
| T-BK-05 | Master data rules BK-R03 … R06: referenced records cannot be deleted; price changes do not change orders | unit |
| T-BK-06 | Invoice report: render the generated invoices to PDF; PdfPig finds number, address, every line, net per rate, VAT per rate and gross equal to `invoices.csv`; multi-page invoice has „Übertrag“ and „Seite 2 von 2“ | integration |
| T-BK-07 | Daily revenue: totals equal the sum of the invoices of the day; empty day prints the hint | integration |
| T-BK-08 | Determinism: two renders with the same data and `Now` are byte-identical (T-DET) | integration |
| T-BK-09 | `sr validate` passes for both report files | build |
| T-BK-10 | Provider parity: the generated data loaded into SQL Server Express gives the same row sets and byte-identical PDFs for both reports as the CSV files (B3 acceptance) | integration (Sql) |
| M-BK-01 | Manual: walk through use cases 1–7 in light and dark theme; print an invoice on the office printer | manual |

---

## 12. Open questions

Each question has options and a recommendation. **All decided by the owner (2026-11-25);** the document follows the decisions. The engine side of BK-Q02 is decided as spec Q41 (package `SimpleReports.Data.InMemory`, hash join in SQL Server's semantics).

### BK-Q01 When is the sample built, given that preview and printing (WP10) and the facade's subreport data (WP11) are not finished?

- (a) Wait until WP10 and WP11 are done, then build the whole sample in one go.
- (b) Build it now in two steps: step 1 with everything except preview and printing, where „Preview“ renders the PDF and opens it in the default PDF viewer and the daily revenue has no subreport yet; step 2 after WP10/WP11 switches to `ShowPreview()`/`Print()` and adds the subreport.
- (c) Build it now with an own temporary print path in the sample (e.g. printing the PDF through the viewer).

**Recommendation: (b).** Master data, CSV store, workflow and both reports do not depend on WP10/WP11, and the sample gives WP11 a realistic C# caller while the facade is designed (`SetData`, `SetSubreportData`, `TryRenderPdf`). (c) builds code that is thrown away.

**Decision:** (a), there is no time pressure to create the sample up. Building the sample app shall be a realistic scenario for using SimpleReports.

### BK-Q02 How do the CSV data reach the reports?

- (a) The application joins the data and supplies one flat row set per report and subreport (`RowSource` + today's `InMemoryDataProvider`; later `SetData`/`SetSubreportData`). Works with today's engine, but the join code lives in the application, the report's `<Data>` must match the flat shape the application builds, and the subreport needs the facade's subreport data (WP11).
- (b) **A CSV data provider in the engine** (backlog [B3](backlog.md#b3--additional-data-providers-postgresql-odbc-in-memory-data)): the report declares the real tables and links in `<Data>`, and `new CsvDataProvider(dataFolder)` reads each table from `<table>.csv` and joins them like a database. The CSV files play the role of the database; the same `.report.xml` runs against SQL Server or a folder of CSV files without changes. Two layers:
  - the **in-memory provider** of B3 (package `SimpleReports.Data.InMemory`, spec Q41, architecture AD44) does the database work on tables registered by name: joins along `<Link>` (inner, left outer; unenforced links as in AD41), table replacements (`ReplaceTable`), the subreport partition by the parent's link values, the requested fields in request order; no filter pushdown (the engine re-checks the selection, AD12, and always sorts, AD6);
  - the **CSV provider** on top only loads files: table name → `<folder>\<name>.csv`, headers are the plain field names, values converted to the `<Field>` types in the invariant format of §6.1 (BK-Q05), files cached and read again when they change on disk.
- (c) Load the CSV files into a `DataSet` and use the ADO.NET adapter, as the VB.NET hosts would. Still needs a join, either in the application (as (a)) or in the engine (as (b)).

**Recommendation: (b).** The sample then uses SimpleReports exactly as a host uses it against SQL Server (BK-Q01 decision: a realistic scenario), its report service shrinks to creating the provider and setting parameters, and the daily revenue's subreport gets its rows from the same provider without `SetSubreportData`. The join logic sits in the in-memory layer, so `DataTable`, JSON and object data get the same joins. Cost: an engine work package before the sample's report step (B3 effort: 3–5 days for the in-memory layer, about 1 day for the CSV layer); join semantics must match SQL Server for nulls, string comparison and trailing blanks, which the engine's Crystal equality (`Engine/InstanceSlices`) already provides. Acceptance: the same data in SQL Server and as CSV files gives the same row sets (B3 notes). The sample is B3's first consumer (B3 question 1).

**Decision:** As recommended

### BK-Q03 Target framework of the application

- (a) `net10.0-windows`: current C#, `System.Text.Json` in the box, the facade's modern target.
- (b) `net48`: the same runtime as the VB.NET hosts.
- (c) Both.

**Recommendation: (a).** The sample is the C# showcase for new applications; the hosts' `net48` x86 path is already covered by `HostSmoke.VB` (T-HOST-01). (c) doubles the build for no new insight.

**Decision:** As recommended

### BK-Q04 Language of the user interface and of the documents

- (a) UI in English, invoice and revenue report in German (de-DE).
- (b) Everything in German.
- (c) Everything in English (en-US culture in the reports).

**Recommendation: (a).** The repository and its readers are English, but the store, the customers and the invoice rules are German, and de-DE output shows the engine's culture handling (decimal comma, `Seite N von M`, long date names). The UI texts sit in one resource file, so a German UI is a later, small change.

**Decision:** UI and reports in German. Documentation in English

### BK-Q05 CSV dialect

- (a) RFC 4180 with comma, decimal point, ISO dates, UTF-8 with BOM: the format of the engine's CSV adapter and of the CLI samples; Excel shows umlauts correctly thanks to the BOM, but a double-click in a German Excel opens all columns in one.
- (b) Semicolon, decimal comma, German dates: opens directly in a German Excel, but differs from the engine's samples and is ambiguous across cultures.
- (c) (a) for storage plus an „Export for Excel“ button that writes (b).

**Recommendation: (a).** The application is the editor of its data; the CSV files are meant to be read by people, Git diffs and Claude, and to be usable directly as engine test data. (c) can follow if someone asks for it.

**Decision:** As recommended

### BK-Q06 Prices: net or gross in the master data, and rounding

- (a) Net prices; VAT per rate on the net sum of the invoice (§7.3). The usual form of an invoice between businesses.
- (b) Gross prices, as on the shop's price board; net and VAT calculated back from the gross sum per rate.
- (c) Net prices with VAT rounded per line.

**Recommendation: (a).** It gives the clearest invoice layout (net lines, VAT block, gross total) and the most interesting report (running totals per rate). (c) causes the classic cent differences between lines and total. (b) suits a counter sale with receipts, which is not the scenario.

**Decision:** As recommended

### BK-Q07 Numbering and immutability of invoices

- (a) Number at „Create invoice“, data copied into `invoices.csv`, PDF archived; reprint = the archived PDF.
- (b) As (a), but reprint renders again from the stored data (always with the current report layout).
- (c) No archive; render from the order every time.

**Recommendation: (a).** An issued invoice must not change, and the archived PDF guarantees that even when the report or the master data change later. The stored copy of the data still allows (b) for tests (T-BK-06). Numbers `RE-yyyy-nnnnn`, without gaps, per year; orders `A-yyyy-nnnnn`.

**Decision:** As recommended

### BK-Q08 Workflow scope

- (a) Draft → Confirmed → Ready → Invoiced → Paid, plus Cancelled (§5).
- (b) Minimal: Draft → Invoiced, plus Cancelled.
- (c) (a) plus credit notes (cancellation of an invoice by a negative invoice).

**Recommendation: (a).** Five steps make the workflow visible and drive the overview page („to deliver today“, „waiting for payment“) without becoming an ERP system. Credit notes (c) need a second document type and the rules for corrections; they are a good later extension that would reuse the invoice report with a flag.

**Decision:** As recommended

### BK-Q09 Basis of the daily revenue

- (a) Invoices by invoice date (what was billed that day).
- (b) Payments by payment date (cash received).
- (c) Orders by delivery date (what was handed over), invoiced or not.

**Recommendation: (a).** It matches the invoices the user prints at the end of the day and gives clean VAT totals. The subreport shows the payment state per invoice, so cash received is visible too; (b) can become a second report later.

**Decision:** As recommended

### BK-Q10 Real names as customers

The customers carry the names of real public figures, most of them living. The sample data adds no personal data about them: addresses, e-mails and phone numbers are visibly fictional (§10.1), and the only fact is the public term of office.

- (a) As requested, with the rules of §10.1 and a note in the sample's README that the names are used as public historical figures and all other data is invented.
- (b) Invented names in the same style.
- (c) Only the names of ministers who have died.

**Recommendation: (a).** The names make the sample memorable and the data is obviously fictional; the note removes any doubt.

**Decision:** (b)

### BK-Q11 Printer selection

- (a) Print to the printer chosen in the settings (default: Windows default printer), without a dialog; the preview's print button uses the same.
- (b) Always show the Windows print dialog.
- (c) (a), plus „Print …“ with the dialog as a second command.

**Recommendation: (c).** Silent printing to a known printer is how the hosts work (spec §6) and keeps the end-of-day routine to one click; the dialog covers the occasional other printer or copy count.

**Decision:** as recommended

### BK-Q12 Data folder and concurrent use

- (a) Working copy in `%LOCALAPPDATA%`, single user, a lock file in the data folder that makes a second instance open read-only.
- (b) Data folder inside the program folder or the repository (`samples/Bakery/data`), no lock.
- (c) A shared folder for several PCs with file locking per write.

**Recommendation: (a).** The checked-in sample data stays unchanged (Git stays clean, „Reset“ always works), the program folder may be read-only, and the lock file prevents two windows from overwriting each other's saves. (c) needs conflict handling far beyond a sample.

**Decision:** as recommended

### BK-Q13 UI architecture

- (a) MVVM with CommunityToolkit.Mvvm (MIT; source generators for properties and commands).
- (b) MVVM by hand (`INotifyPropertyChanged`, own `RelayCommand`).
- (c) Code-behind, as in small tools.

**Recommendation: (a).** A sample is read and copied; MVVM keeps the pages testable and the toolkit removes the boilerplate that would otherwise dominate the code. One more MIT package, used only by the sample.

**Decision:** as recommended

### BK-Q14 Place in the implementation plan

- (a) As part of WP16 (documentation and samples), started now (BK-Q01 b).
- (b) As its own work package WP19 „Sample application“, effort 6–9 days (step 1: 4–6, step 2: 2–3).
- (c) After M3 (host parity), so that it does not compete with the critical path.

**Recommendation: (b).** It has its own deliverable, tests and dependencies (WP10, WP11, B3), and the plan's effort figures stay honest. It runs beside the critical path (WP8 → WP11 → WP15). B3's in-memory and CSV providers become an engine work package of their own (e.g. WP20, 4–6 days) that WP19 depends on (BK-Q02).

**Decision:** as recommended

---

## 13. Steps

| Step | Content | Depends on | Effort (days) |
|---|---|---|---|
| SA1 | Projects, CSV store, lock file, domain, calculation, numbers, generator; T-BK-01…05 | – | 1.5–2 |
| SA2 | Shell (window, band, navigation), master data pages, settings | SA1 | 1.5–2 |
| SA3 | Orders list, order page, workflow, overview | SA1, SA2 | 1–1.5 |
| SA4 | Invoice and daily revenue reports with subreport on the CSV provider, report service, PDF; T-BK-06…10 | SA1, WP20 | 1–1.5 |
| SA5 | Preview, „Print“ and „Print …“, README | WP10 | 1–2 |

Total 6–9 days: work package **WP19** of the [implementation plan](implementation_plan.md). It depends on **WP20** (in-memory and CSV providers, backlog B3, 4–6 days) and WP10, and starts when both are done (BK-Q01 decision a). WP11 is done.

---

## 14. As built (WP19, 2026-11-30)

Steps SA1–SA5 are built in `samples/Bakery` and `tests/Bakery.Tests`; T-BK-01 … T-BK-10 run in `build.ps1` (T-BK-10 in the SQL step, the reprint in the print step). **Open: M-BK-01** (owner), on the office printer and in both themes.

Where the build differs from, or completes, the sections above:

| Section | As built |
|---|---|
| §9.1 targets | `Bakery.Core` is `net10.0-windows`, because a `net10.0` project cannot reference the facade. `Bakery.App` names the Windows SDK version 10.0.19041 for `Windows.Data.Pdf` (next row). |
| BK-R15 reprint | SimpleReports does not read PDF files, so „Rechnung anzeigen“ and „Rechnung drucken“ draw the archived PDF with Windows' own PDF renderer (`ArchivedPdf`, printed at 600 dpi), without another package. The invoice card of the reports page uses the archived PDF too. If the file is missing, it is made again from the stored data. |
| BK-R14 create invoice | The PDF is rendered **before** anything is written: the new tables are registered at a `CsvDataProvider` and take the place of their files. Order, invoice, counter and PDF are then written in one save; a report error takes no number. |
| BK-R22 preview | The engine's preview button always opened the print dialog. New overload `Report.ShowPreview(owner, printerName)`: its print button prints to that printer without a dialog (architecture §10). |
| BK-R32, §7.1 logo | A report finds images in its own folder only (SR4010). The report service copies the report file and the logo side by side into a temporary working folder, again when one of them changes; BK-R24 holds. |
| §7.2 totals | The VAT of a day must be the sum of its invoices' rounded VAT (T-BK-07), which rows grouped by category cannot give. The totals block is a subreport of its own, grouped by invoice, with running totals evaluated once per invoice. The VAT by product and category is the unrounded share, so it can differ from the total by cents. |
| §7.2 subreports | Both are linked by the invoice date, because a subreport link takes a field of the parent, not a parameter. |
| BK-R07 | Changes stay with their record while another record of the page is selected (the list marks them); leaving the page saves or discards all of them. |
| BK-R33, §6.3 | Several files are written as one: temporary files, a commit file, then the replacements; a crash after the commit file is completed at the next start, a file that cannot be replaced (open in Excel) undoes the save. |
| BK-R33 data errors | Also errors: a missing file, a missing known column, a duplicate key, a line without its order, a VAT rate other than 7 or 19. |
| BK-R35 | The lock also holds the process number and its start time, and stays open while the application runs. A lock left by **another** machine must be deleted by hand. |
| §10.4 | The two invoices longer than one page have 36 and 45 lines, all other orders 1 to 8. |
| BK-R31 | Reset replaces the application's own files and archived invoices; other files in the folder stay. |
| §9.1 | Option `--home <folder>` in place of `%LOCALAPPDATA%\SimpleReports.Bakery`. |

Findings for the engine: a running total that counted no record is **null**, so `{#Net7} = 0` is not true and an amount added to it is null; the invoice asks `IsNull` through a formula. The reference does not say it, and no Crystal case has checked it (implementation plan §7).
