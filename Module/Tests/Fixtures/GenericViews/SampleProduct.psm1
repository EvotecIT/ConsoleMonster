# A sample product module: typed results in the SampleProduct namespaces and one generic default view for all of them.
# Import ConsoleMonster first; a real product ships ConsoleMonster.PowerShell.Display with its own binaries.
$core = [ConsoleMonster.Terminal].Assembly
$displayPath = Join-Path (Split-Path $core.Location) 'ConsoleMonster.PowerShell.Display.dll'
$display = if ($PSEdition -eq 'Core') {
    [System.Runtime.Loader.AssemblyLoadContext]::GetLoadContext($core).LoadFromAssemblyPath($displayPath)
} else {
    [Reflection.Assembly]::LoadFrom($displayPath)
}
$references = @($core.Location, $display.Location, [System.Management.Automation.PSObject].Assembly.Location)
$compile = @{}
if ($PSEdition -eq 'Core') {
    $references += @(Get-ChildItem (Join-Path $PSHOME 'ref') -Filter *.dll | ForEach-Object { $_.FullName })
    $compile.CompilerOptions = '/nowarn:1701'
} else {
    $references += 'System.Core'
}
$assemblyPath = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N') + '.dll')
try {
    Add-Type -Path (Join-Path $PSScriptRoot 'SampleProduct.cs') -ReferencedAssemblies $references -OutputAssembly $assemblyPath @compile
    $bytes = [IO.File]::ReadAllBytes($assemblyPath)
    # The product types must see the same display assembly as the broker.
    $assembly = if ($PSEdition -eq 'Core') {
        $stream = [IO.MemoryStream]::new($bytes)
        try { [System.Runtime.Loader.AssemblyLoadContext]::GetLoadContext($core).LoadFromStream($stream) } finally { $stream.Dispose() }
    } else {
        [Reflection.Assembly]::Load($bytes)
    }
} finally {
    if (Test-Path -LiteralPath $assemblyPath) { Remove-Item -LiteralPath $assemblyPath }
}
$script:Samples = $assembly.GetType('SampleProduct.Samples', $true)
$script:Lease = $assembly.GetType('SampleProduct.Views', $true)::Register()
$ExecutionContext.SessionState.Module.OnRemove = { $script:Lease.Dispose() }

function Get-SampleProcess {
    param([int] $Count = 12)
    $script:Samples::Processes($Count)
}

function Get-SampleCertificateTemplate {
    param([string[]] $Name = @('Machine-LabV2'))
    foreach ($item in $Name) { $script:Samples::Template($item) }
}

function Get-SampleComputer {
    $script:Samples::Computers()
}

function Get-SampleIdentity {
    param([string] $Name = 'Domain Admins')
    $script:Samples::Identity($Name)
}

function Get-SampleAlert {
    param([int] $Count = 12)
    $script:Samples::Alerts($Count)
}

function Get-SampleFinding {
    param([int] $Count = 8)
    $script:Samples::Findings($Count)
}

Export-ModuleMember -Function Get-SampleProcess, Get-SampleCertificateTemplate, Get-SampleComputer, Get-SampleIdentity, Get-SampleFinding, Get-SampleAlert
