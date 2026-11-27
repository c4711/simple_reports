# Task 02: delivery notes with their items

Write a SimpleReports report `delivery.report.xml` in this folder, with sample data for it.

## The data

Two database tables.

`deliveries`, one row per delivery note:

| Column | Type |
|---|---|
| `DeliveryNo` | whole number |
| `Customer` | text |
| `Street` | text |
| `City` | text |
| `DeliveryDate` | date |

`delivery_items`, the items of the delivery notes:

| Column | Type |
|---|---|
| `DeliveryNo` | whole number, the delivery note the item belongs to |
| `ItemNo` | whole number, 1, 2, 3 … within a delivery note |
| `Article` | text |
| `Qty` | whole number |
| `Weight` | number, kg per piece, may be empty |

Make up 4 delivery notes in November 2026. One has no items, one has more than 40 items, the others 2 to 6. Give a few items no weight.

## The report

- A4 portrait, margins 20 mm, German formats (dates like 03.11.2026, numbers like 1.234,5).
- One delivery note per page: a new page for each delivery note.
- At the top of each delivery note: "Lieferschein" and the delivery number in bold, the date at the right, and the customer's name, street and city as an address block.
- Below, the items in a **subreport** that receives the delivery number from the delivery note: a header line (Pos., Artikel, Menge, Gewicht), then one line per item sorted by item number: item number, article, quantity, and the weight of the line (quantity × weight per piece) with one decimal and "kg". An item without weight shows "–" instead.
- Below the items, inside the subreport: the number of items and the total weight of the delivery note.
- A delivery note without items shows "Keine Positionen" instead of the item table.
- A delivery note with more items than fit on one page continues on the next page.
- Bottom right of each page: "Seite N von M".

## Acceptance list

1. `sr validate delivery.report.xml` reports no errors.
2. `sr render delivery.report.xml` exits with 0.
3. Each delivery note starts on a new page, with its own number, date and address.
4. Every delivery note lists only its own items, sorted by item number.
5. Line weights and the total weight are right; items without weight show "–" and do not count in the total weight.
6. The delivery note without items shows "Keine Positionen" and no item header.
7. The long delivery note continues on the next page, and the next delivery note still starts on a page of its own.
8. Dates and numbers use the German formats asked for.
9. Every page has "Seite N von M" at the bottom right.
