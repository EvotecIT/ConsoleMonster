# An invented product module: typed results in the Contoso.Inventory namespaces and one generic console view for all of
# them. A real product compiles Contoso.Inventory.cs into its own assembly and ships ConsoleMonster.PowerShell.Display
# beside it; this sample compiles it on import, against the display assembly the ConsoleMonster module loaded.
$core = [ConsoleMonster.Terminal].Assembly
$displayPath = Join-Path (Split-Path $core.Location) 'ConsoleMonster.PowerShell.Display.dll'
$display = if ($PSEdition -eq 'Core') {
    [System.Runtime.Loader.AssemblyLoadContext]::GetLoadContext($core).LoadFromAssemblyPath($displayPath)
} else {
    [Reflection.Assembly]::LoadFrom($displayPath)
}
$references = @($core.Location, $display.Location,
    [System.Management.Automation.PSObject].Assembly.Location)
$compile = @{}
if ($PSEdition -eq 'Core') {
    $references += @(Get-ChildItem (Join-Path $PSHOME 'ref') -Filter *.dll | ForEach-Object {
        $_.FullName
    })
    $compile.CompilerOptions = '/nowarn:1701'
} else {
    $references += 'System.Core'
}
$assemblyPath = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N') + '.dll')
try {
    $source = Join-Path $PSScriptRoot 'Contoso.Inventory.cs'
    Add-Type -Path $source -ReferencedAssemblies $references -OutputAssembly $assemblyPath @compile
    $bytes = [IO.File]::ReadAllBytes($assemblyPath)
    # The product types must see the same display assembly as ConsoleMonster.
    $assembly = if ($PSEdition -eq 'Core') {
        $stream = [IO.MemoryStream]::new($bytes)
        try {
            [System.Runtime.Loader.AssemblyLoadContext]::GetLoadContext($core).LoadFromStream($stream)
        } finally { $stream.Dispose() }
    } else {
        [Reflection.Assembly]::Load($bytes)
    }
} finally {
    if (Test-Path -LiteralPath $assemblyPath) { Remove-Item -LiteralPath $assemblyPath }
}
$script:Samples = $assembly.GetType('Contoso.Inventory.Samples', $true)
$script:Lease = $assembly.GetType('Contoso.Inventory.Views', $true)::Register()
$ExecutionContext.SessionState.Module.OnRemove = { $script:Lease.Dispose() }

function Get-InventoryProcess {
    param([int] $Count = 12)
    $script:Samples::Processes($Count)
}

function Get-InventoryTemplate {
    param([string] $Name = 'WebServer')
    $script:Samples::Template($Name)
}

function Get-InventoryComputer {
    $script:Samples::Computers()
}

Export-ModuleMember -Function Get-InventoryProcess, Get-InventoryTemplate, Get-InventoryComputer
