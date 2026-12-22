param(
    [ValidateSet('Manifest', 'Build', 'Publish')]
    [string] $ConfigurationGateMode = 'Build',

    [string] $ConfigPath = "$PSScriptRoot/project.build.json",

    [Nullable[bool]] $UpdateVersions,

    [Nullable[bool]] $Build,

    [Nullable[bool]] $PublishNuget,

    [Nullable[bool]] $PublishGitHub,

    [Nullable[bool]] $Plan,

    [string] $PlanPath,

    # Publishing only: continue a release that already published some packages.
    [switch] $Resume
)

Import-Module PSPublishModule -Force -ErrorAction Stop

$invokeParams = @{
    ConfigPath     = $ConfigPath
    UpdateVersions = @{
        Manifest = $true
        Build    = $true
        Publish  = $true
    }[$ConfigurationGateMode]
    Build          = @{
        Manifest = $false
        Build    = $true
        Publish  = $true
    }[$ConfigurationGateMode]
    PublishNuget   = @{
        Manifest = $false
        Build    = $false
        Publish  = $true
    }[$ConfigurationGateMode]
    PublishGitHub  = @{
        Manifest = $false
        Build    = $false
        Publish  = $true
    }[$ConfigurationGateMode]
    Plan           = $ConfigurationGateMode -eq 'Manifest'
}

if ($null -ne $UpdateVersions) { $invokeParams.UpdateVersions = $UpdateVersions }
if ($null -ne $Build) { $invokeParams.Build = $Build }
if ($null -ne $PublishNuget) { $invokeParams.PublishNuget = $PublishNuget }
if ($null -ne $PublishGitHub) { $invokeParams.PublishGitHub = $PublishGitHub }
if ($null -ne $Plan) { $invokeParams.Plan = $Plan }
if ($PlanPath) { $invokeParams.PlanPath = $PlanPath }

# The release tag goes on the checked-out commit, so that commit must already carry the version, changelog and website
# (Build/Prepare-Release.ps1 makes it). The check returns the configuration pinned to that version. Without the catch, an
# error PowerShell only ends a statement for (a missing git, a failed conversion) would let the publish continue.
if (($invokeParams.PublishNuget -or $invokeParams.PublishGitHub) -and -not $invokeParams.Plan) {
    try { $invokeParams.ConfigPath = & (Join-Path $PSScriptRoot 'Test-ReleaseCommit.ps1') -ConfigPath $ConfigPath -Resume:$Resume } catch { throw }
}

Invoke-ProjectBuild @invokeParams -ExitCode
