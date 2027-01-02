using System.Management.Automation;

namespace ConsoleMonster.PowerShell {
    /// <summary>Shows objects as a table with fitted columns, readable values and optional grouping.</summary>
    /// <remarks>
    /// <para>Pipe one object per row. Property is an ordered array: a string selects a property, and a hashtable configures a column. Name identifies the column and reads the like-named property by default. Expression can override the value with a different property name or with a script block that receives the row as $_.</para>
    /// <para>Header changes the displayed heading. Presenter formats the cell value, such as rendering a byte count as a human-readable size. Priority affects which columns are kept when the grid has too little room. GroupBy adds group headings. ShowTotals automatically sums eligible numeric columns other than the key column and columns using the Identifier presenter. The column name can influence the default presenter. An explicit Presenter overrides that default, and an explicit Aggregate controls the total for its column. Wrap keeps long text readable. The renderer can use labelled cards for narrow output.</para>
    /// <para>A date keeps its own time: a UTC value is followed by UTC, and a value with another offset by that offset. Columns that hold text have no total, and a line below the table names them. Redirect the output with &gt; to save it as text; Export-ConsoleFrame writes HTML, Markdown and pictures.</para>
    /// <para>Every value is shown, also passwords and tokens that Show-Console would mask. Leave such columns out with Property.</para>
    /// <para>Show-ConsoleTable displays the table immediately. Use New-ConsoleTable to place a table in a layout or pass it to Export-ConsoleFrame. Enable-ConsoleFormatting opts into ConsoleMonster's display for ordinary prompt output.</para>
    /// </remarks>
    /// <example><para>Display up to eight processes with three columns in the order given by Property. The last column reads WorkingSet64 and automatically displays the byte count in a readable size.</para><code>
    /// Get-Process | Select-Object -First 8 |
    ///     Show-ConsoleTable -Property ProcessName, Id, WorkingSet64 -Title 'Running processes'</code></example>
    /// <example><para>Group the inventory by Site. Cores totals 16, with group subtotals of 12 for East and 4 for West. The sites appear in the group headings. Add -ShowGroupColumn to repeat Site in the rows.</para><code>
    /// $inventory = @(
    ///     [pscustomobject]@{ Site = 'East'; Server = 'WEB01'; Cores = 4 }
    ///     [pscustomobject]@{ Site = 'East'; Server = 'SQL01'; Cores = 8 }
    ///     [pscustomobject]@{ Site = 'West'; Server = 'WEB02'; Cores = 4 }
    /// )
    /// $inventory | Show-ConsoleTable -ShowTotals -Property Site, Server, Cores -GroupBy 'Site'</code></example>
    /// <example><para>Calculate memory in MiB. The Property array mixes a plain property name with a calculated-column descriptor. ConsoleMonster evaluates Expression with $_ set to the process for that row. It divides WorkingSet64 by PowerShell's 1MB multiplier (1,048,576 bytes) and rounds the result to one decimal place.</para><code>
    /// Get-Process | Select-Object -First 5 | Show-ConsoleTable -Property @(
    ///     'ProcessName'
    ///     @{
    ///         Name = 'MemoryMiB'
    ///         Expression = { [math]::Round($_.WorkingSet64 / 1MB, 1) }
    ///     }
    /// )</code></example>
    /// <example><para>Wrap long notes in a 60-cell report. -CardsBelow 0 disables the width-based switch to cards. Wrap lets the Notes value continue on following lines in the grid.</para><code>
    /// @(
    ///     [pscustomobject]@{ Task = 'Backup'; Notes = 'Verified the report and checked the retained files.' }
    ///     [pscustomobject]@{ Task = 'Review'; Notes = 'Ready for the next scheduled maintenance window.' }
    /// ) | Show-ConsoleTable -Wrap -Property Task, Notes -Width 60 -CardsBelow 0</code></example>
    /// <example><para>Render a visible marker beside the Pass and Warn values. The StatusProperty value names the input property whose values should be interpreted as statuses. Property still controls which columns are present and their order.</para><code>
    /// @(
    ///     [pscustomobject]@{ Check = 'Storage'; Status = 'Pass'; Detail = '42 GB free' }
    ///     [pscustomobject]@{ Check = 'Queue'; Status = 'Warn'; Detail = '12 items waiting' }
    /// ) | Show-ConsoleTable -Property Check, Status, Detail -StatusProperty 'Status'</code></example>
    /// <example><para>Display a table and pass the original process objects along. Measure-Object counts those process objects. It receives up to five of them because PassThru preserves the input after display.</para><code>
    /// Get-Process | Select-Object -First 5 |
    ///     Show-ConsoleTable -PassThru -Property ProcessName, Id |
    ///     Measure-Object</code></example>
    /// <example>
    /// <para>Give an event-count report a short heading and reserve lower priority for a long description. This adapts the event-log-summary gallery's table of top event IDs. Header changes Meaning to Description while Name still reads Meaning. The key column identifies each row. Reduce Width to see how the grid treats the description when it cannot fit.</para>
    /// <code>
    /// $events = @(
    ///     [pscustomobject]@{ Id = 1014; Count = 52; Meaning = 'Name resolution timed out' }
    ///     [pscustomobject]@{ Id = 7031; Count = 48; Meaning = 'Service terminated unexpectedly' }
    /// )
    /// $events | Show-ConsoleTable -Title 'Top event IDs' -Width 70 -CardsBelow 0 -Property @(
    ///     @{ Name = 'Id'; Key = $true }
    ///     @{ Name = 'Count'; Priority = 10 }
    ///     @{ Name = 'Meaning'; Header = 'Description'; Priority = 1; MinWidth = 25 }
    /// )</code>
    /// </example>
    /// <example>
    /// <para>Display the two recorded times as 12:00 and 12:05 UTC regardless of the local time zone. Presentation takes a PresentationOptions object. PowerShell converts the hashtable to that object. TimeZone affects absolute timestamps, while Now is the optional reference time for relative dates.</para>
    /// <code>
    /// $records = @(
    ///     [pscustomobject]@{ Name = 'Build'; RecordedAt = [datetimeoffset]'2026-10-21T08:00:00-04:00' }
    ///     [pscustomobject]@{ Name = 'Test'; RecordedAt = [datetimeoffset]'2026-10-21T08:05:00-04:00' }
    /// )
    /// $columns = 'Name', @{ Name = 'RecordedAt'; Presenter = 'Date' }
    /// $records | Show-ConsoleTable -Property $columns -Presentation @{ TimeZone = [TimeZoneInfo]::Utc }</code>
    /// </example>
    /// <example>
    /// <para>Colour numbers by threshold and format them. The columns are the positional argument, and the objects come from the pipeline, as with Format-Table.</para>
    /// <code>
    /// $disks = @(
    ///     [pscustomobject]@{ Name = 'C:'; Used = 0.71 }
    ///     [pscustomobject]@{ Name = 'D:'; Used = 0.96 }
    /// )
    /// $disks | Show-ConsoleTable Name, @{ Name = 'Used'; Format = 'P0'; Align = 'Right'; WarnAbove = 0.8; FailAbove = 0.9 }</code>
    /// </example>
    /// <example>
    /// <para>List a folder with its total size. Folders have no size, so their cell stays empty and the total counts the files.</para>
    /// <code>Get-ChildItem | Show-ConsoleTable Name, Length, LastWriteTime -ShowTotals</code>
    /// </example>
    /// <example>
    /// <para>Add up a column of a CSV file. Import-Csv reads every value as text, so the calculated column turns it into a number first.</para>
    /// <code>
    /// 'Name,MemoryGB', 'WEB01,16', 'SQL01,64' | Set-Content ./servers.csv
    /// Import-Csv ./servers.csv |
    ///     Select-Object Name, @{ Name = 'MemoryGB'; Expression = { [double] $_.MemoryGB } } |
    ///     Show-ConsoleTable -ShowTotals</code>
    /// </example>
    [Cmdlet(VerbsCommon.Show, "ConsoleTable", DefaultParameterSetName = "Objects", HelpUri = "https://consolemonster.dev/powershell/commands/show-consoletable/")]
    public sealed partial class CmdletShowConsoleTable : ConsoleDisplayCmdlet, IDynamicParameters {
        private RuntimeDefinedParameterDictionary? _piped;

        /// <inheritdoc />
        protected override string RequestedView => "Table";

        /// <inheritdoc />
        public object? GetDynamicParameters() => _piped = PositionalData.PipedParameter(InputObject);

        /// <inheritdoc />
        protected override void BeginProcessing() {
            // With piped objects, the positional argument names the columns, as in Format-Table.
            if (PositionalData.Columns(this, InputObject, Property != null) is object[] columns) { Property = columns; InputObject = null; }
            base.BeginProcessing();
        }

        /// <inheritdoc />
        protected override void ProcessRecord() {
            if (_piped != null && MyInvocation.ExpectingInput) { InputObject = PositionalData.Piped(_piped); }
            base.ProcessRecord();
        }
    }
}
