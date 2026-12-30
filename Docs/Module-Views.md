# Module-owned console views

To restyle a command you do not maintain, register a view in your own session instead; the [guide](https://consolemonster.dev/guides/restyle-commands/) walks through it.

A module can ship ConsoleMonster views with **no required module or package dependency**. Put `<ModuleName>.consoleviews.psd1` beside its manifest. ConsoleMonster discovers files for already loaded modules when formatting is enabled or a ConsoleMonster view is built, including modules imported after ConsoleMonster.

```powershell
# Contoso.Servers.consoleviews.psd1
@{
    SchemaVersion = 1
    Views = @(
        @{
            TypeName = 'Contoso.Server'
            View = 'Table'
            Property = @(
                'Name'
                @{ Name = 'Health'; Expression = 'State'; Presenter = 'StatusWord' }
                'Uptime'
            )
            GroupBy = 'Site'
            Group = 'ContosoServers'
        }
    )
}
```

The file is a PowerShell data file, loaded with `Import-PowerShellDataFile`. It contains property names and declarative column options, with no script blocks, commands or executable shapers. `SchemaVersion` is `1`; `Views` contains entries with a `TypeName`, optional `View` (`Table`, `Cards`, `Tree`, `Inspector`, `Chart`), `Property`, `GroupBy` and `Group`. `GroupBy` is a property name. The whole file is validated before any registration is installed. Invalid automatically discovered files produce a warning; explicit imports report the error.

The supplying module continues to return ordinary typed objects when ConsoleMonster is absent. It does not import ConsoleMonster or register a formatter itself. Its users choose whether to enable default views or invoke a formatter directly:

```powershell
Import-Module Contoso.Servers
Import-Module ConsoleMonster
Enable-ConsoleFormatting
Get-ContosoServer

# Explicit formatting and export use the same registered columns.
Get-ContosoServer | New-ConsoleTable | Export-ConsoleFrame -Format Markdown
```

Files extend the existing `Register-ConsoleView` registry. An explicit registration takes precedence over automatically discovered module data. Registrations belong to the current PowerShell runspace. Disabling session formatting preserves registrations for later use.

```powershell
# Import a non-conventional location explicitly.
Register-ConsoleView -Path ./views/Contoso.Servers.consoleviews.psd1

# Executable expressions belong in an explicit registration in the current session.
Register-ConsoleView -TypeName Contoso.Server -Property Name, @{
    Name = 'UptimeDays'
    Expression = { $_.Uptime.TotalDays }
    FormatString = 'N1'
}

Unregister-ConsoleView -TypeName Contoso.Server
```

Discovery does not import other modules or alter their objects. A discovered module is inspected once per session; use `Register-ConsoleView -Path` to reload a file during development. Existing explicit registrations are kept during automatic discovery. PowerShell's own named `Format-* -View` definitions remain separate and come from `.format.ps1xml` files.

For .NET code, declare the equivalent columns in the existing table API. The `.consoleviews.psd1` discovery convention belongs to PowerShell modules.

```csharp
using ConsoleMonster.Presenters;
using ConsoleMonster.Widgets;

var table = new Table { RecordViewRows = 0 };
table.Column("Name");
table.Column(new TableColumn("Health") { Presenter = CellPresenters.StatusWord });
table.Values("alpha", "Pass");
```

The test fixture under `Module/Tests/Fixtures/EverydayViews` is a complete dependency-free example module. Product-specific ADX, Cx, CertNoob and TestimoX view designs are supplied by their owning modules.

## Product module integration

A compiled product module (an assessment toolkit with hundreds of commands, say) can give every result type a readable
console view without writing one view per type. It references `ConsoleMonster.PowerShell.Display`, acquires a lease
when it is imported and registers one generic view for its namespaces:

```csharp
// In the module's import hook; dispose the lease from its removal hook.
ModuleLease lease = DefaultDisplay.RegisterModule("Contoso.Inventory", moduleVersion, ownedTypeNames, minimumFeatureLevel: 5);
DefaultDisplayGenericView view = lease.RegisterGenericView("Contoso.Inventory.Generic", new Version(1, 0), new[] { "Contoso.Inventory" });
view.SeverityMembers.Add("Severity");   // optional: rank capped records worst first
```

The namespace `Contoso.Inventory` covers `Contoso.Inventory.Server` and `Contoso.Inventory.Reports.Summary`. A type
uses the generic view only when nothing else claims it: exact views, family views (`IncludeDerivedTypes`), user views
(`Register-ConsoleView`) and PowerShell format data (`.format.ps1xml`) all take precedence. Set `OverrideFormatData`
to replace format data, or `Filter` to keep particular types native. Collections, enums, delegates, exceptions and
widgets are never covered, and product modules cannot register `System`, `Microsoft`, `ConsoleMonster` or
`Deserialized` namespaces. The view follows the same host rules as other default views: only a real local console
renders it, while redirection, remoting, transcripts, CI and explicit `Format-*` or `Out-String` stay native.

The generic view chooses its shape from the records:

- One record, or up to 10 records whose fields would need more than about two screen widths, become cards: the
  record's name (`Name`, `DisplayName`, `SamAccountName`, `ComputerName`, `HostName`, `DnsHostName`, `Title`,
  `Label`, `Key` or `Id`) as the title, then each field that has a value, and a muted `+N empty` count.
- More records become a table. The name column comes first and never hides; other columns rank by how often they
  are filled, whether their values differ and how long they are, so constant and sparse columns hide first when the
  window is narrow. A table keeps at most 12 columns and counts the rest below it.
- Empty values are hidden: null, blank text, empty collections, an empty `Guid` and a `None` flag.
- Booleans, dates (relative in tables, absolute and relative on cards), durations, identifiers and status words use the
  same presenters as other ConsoleMonster tables.
- A table lifts text that is the same on every shown row (up to three columns, such as one computer name for every
  process) into its header line with the record count: `WS-0142 · 300 processes`. Cards keep every field.
- Sizes and durations come from declared units, never from a guess at a name (`MinimumKeySize` is bits). Declare them on
  the view, by exact name or a `*` pattern, or on the member:

  ```csharp
  view.Units["MemoryUsage"] = DefaultDisplayUnit.Bytes;
  view.Units["*Bytes"] = DefaultDisplayUnit.Bytes;
  view.Units["TimeoutMs"] = DefaultDisplayUnit.Milliseconds;

  [DefaultDisplayUnit(DefaultDisplayUnit.Kilobytes)] public long QuotaKb { get; set; }
  ```

  Bytes, kilobytes and megabytes show as KB, MB or GB; milliseconds and seconds as durations. A product can also use an
  attribute of its own named `DisplayUnitAttribute` whose first argument names the unit, without referencing this
  assembly.
- Nested objects show their name member, or their own `ToString()` when the type overrides it, never the type name.
  Collections show their first three items and how many follow (`Client Authentication, Server Authentication,
  Smart Card Logon … +2`); byte arrays show as hex.
- These values stand for "no value" and show as a muted word: `DateTime` and `DateTimeOffset` minimum and maximum,
  and `TimeSpan` minimum and maximum, are `never`; `Int32`, `Int64`, `UInt32` and `UInt64` minimum and maximum are
  `never` in members whose names end in `Days` or contain `Logon` or `Login`, and `not reported` elsewhere.

### Records that hold large objects

A view holds records until their scope ends, within a budget of 16 MB. ConsoleMonster measures every record through its
fields for that, and one with more than about 8,000 nested values doesn't fit. A view without a row limit then leaves the
records to PowerShell. The generic view with a row limit shows the rows it has room for and counts the others. When your
records hold large objects that the view doesn't show, state their size instead. `RecordSize` needs ConsoleMonster 3.4.0
or later:

```csharp
DefaultDisplayRegistration findings = lease.Register(typeof(Finding).FullName, "Contoso.Findings", new Version(1, 0),
    DefaultDisplayBatch.Collect, null, (batch, _) => FindingsTable(batch), runtimeType: typeof(Finding));
findings.RecordSize = value => 1024 + ((Finding)value).Events.Count * 4096L;
```

The function runs for every record, so it must not load data. Pass `minimumFeatureLevel: 6` when you register the module.

### What the generic view reads

The view reads public fields and auto-properties through their storage, so it never runs a product getter that could
query a directory or the network. Set `ReadComputedProperties` when every computed property of the covered types is
cheap and has no side effects. A nested object without a name member shows through its own `ToString()` override, and
collections are counted and previewed through `ICollection`, so keep those free of lookups too.

### Row limits

Collected views stop at a row limit and end with a muted `+N more` line; in PowerShell it adds
`pipe to Format-Table for every row`. A generic view shows 50 table rows or 10 cards. It holds at most that many
records in the console, within the view's byte budget: without a severity member the first rows draw as soon as they
arrive and later records are only counted, so thousands of results never wait in memory. Exports
(`Export-ConsoleFrame`) collect their input first and show the same first rows. With a severity member it keeps the worst records seen so far and draws them
worst first in the console (`Critical` and `Fatal`, then `Error`, `Fail` and `High`, then `Warning` and `Medium`, then the rest;
numbers rank higher as worse).

An explicit `Collect` registration whose builder returns a `Table` also stops at 50 rows, with every record still
passed to the builder so totals stay whole. Set `RowLimit` on a registration or generic view to change the limit, or 0
to show every record, and `SeverityMember` on a registration to order its records worst first. For one session,
`$ConsoleViewLengthPreference = 'Full'` (or `CONSOLEMONSTER_VIEW_LENGTH=Full` for exports) shows every record.

### Recordings and diagnostics

`Invoke-ConsoleRecording` runs each top-level statement of its script as its own submission, as if typed at the prompt,
so a recording shows the same views as the console. A script with a `param()`, `begin`, `process` or `dynamicparam`
`clean` block, a top-level `trap` or `return`, or class or enum definitions, runs as one submission instead; it still gets default views, but only
from modules the recorded child has imported before the script starts. The child is a new PowerShell process that
imports only ConsoleMonster, so a product module imported in the calling session is not there: import it in the
recorded script, as its own statement. When a registered view stays native, set
`$VerbosePreference = 'Continue'` to see why, once per reason:
`ConsoleMonster view 'Contoso.Inventory.Generic' used native formatting because output is redirected.`

`Module/Tests/Fixtures/GenericViews` is a small sample product with processes, a wide certificate template, computers
with `never` logons, nested identities and ranked findings.
