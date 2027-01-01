# Workbook analysis

Open **Analyze** to review the current calculation. Select an address to inspect it on the sheet. Use **Error** for reported calculation errors, **Review** for patterns worth checking and **Info** for properties that can make a calculation harder to follow. A review item can be intentional. The analyzer never changes cell contents.

Search by sheet, address, rule ID, title or detail. **All** includes all active severities. **Suppress** hides one rule at one sheet address for the lifetime of the window, including subsequent edits and rescans at that address. Choose **Suppressed** and **Restore** to undo it. Closing the window clears suppressions.

**Export findings…** creates a new local JSON file containing the scan count, partial flag and all collected findings across pages and filters, including suppressed items. Each entry contains the sheet, address, rule ID, severity, title, detail and suppression state. Check the report before sharing it because diagnostic messages can contain workbook data.

## Rules

| ID | Severity | What to check |
| --- | --- | --- |
| SC001 | Error | The current value is an error. Use Errors to trace its inputs. |
| SC002 | Review | A constant sits between formulas in a row or column. Check for an intentional override. |
| SC003 | Error | The engine reported a circular reference. The displayed value can still be numeric. |
| SC004 | Review | The engine reported another calculation diagnostic. Read its message. |
| SC005 | Review | A blank cell interrupts two adjacent formulas one cell away on opposite sides. |
| SC006 | Review | A text input has leading or trailing whitespace that can affect comparisons. |
| SC007 | Review | A short text input looks numeric in invariant format. Leading-zero identifiers are excluded. |
| SC008 | Review | A text input begins with an equals sign after trimming. |
| SC009 | Review | A text input sits between two numbers in a column. |
| SC010 | Info | A formula is in a hidden row or column. |
| SC011 | Info | A reference spans all rows or all columns. |
| SC012 | Info | The formula read at least 32 direct input ranges. |
| SC013 | Info | The formula read at least three input sheets. |
| SC014 | Review | A single-cell reference read a blank. Check whether a value was expected. |
| SC015 | Review | IFERROR can hide unexpected error types. |
| SC016 | Info | The formula mentions a clock or random function that can change between calculations. |
| SC017 | Review | INDIRECT or OFFSET can change the reference target. |
| SC018 | Review | The formula text contains a reference error token. |
| SC019 | Info | A formula has at least 256 characters. Consider naming intermediate calculations. |

SC011–SC014 use references recorded during the last calculation. SC015–SC018 match formula text and can include inactive branches. They skip quoted strings, quoted sheet names and simple bracketed labels. These patterns can miss unusual syntax.

## Limits

The scan examines up to 25,000 populated cells, 25,000 sheets and 25,000 calculation diagnostics, and collects at most 2,000 findings. It uses the first diagnostic at each cell. It checks up to 256 input ranges per formula without expanding whole columns. Formula text checks stop above 8,192 characters except for the length check. The panel and JSON mark truncated scans as partial. Results appear in pages of 20. After an edit, reopen Analyze or use **Rescan** to refresh.
