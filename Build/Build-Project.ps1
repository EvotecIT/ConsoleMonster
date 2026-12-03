param(
    [ValidateSet('Manifest', 'Build', 'Publish')]
    [string] $ConfigurationGateMode = 'Build',

    [string] $ConfigPath = "$PSScriptRoot/project.build.json",

    [Nullable[bool]] $UpdateVersions,

    [Nullable[bool]] $Build,

    [Nullable[bool]] $PublishNuget,

    [Nullable[bool]] $PublishGitHub,

    [Nullable[bool]] $Plan,

    [string] $PlanPath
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

# A release needs its changelog entries before it publishes; afterwards they move into the version's own section.
$changelogScript = Join-Path $PSScriptRoot 'Update-Changelog.ps1'
if ($invokeParams.PublishNuget -or $invokeParams.PublishGitHub) { & $changelogScript -Check }

Invoke-ProjectBuild @invokeParams -ExitCode
if (($invokeParams.PublishNuget -or $invokeParams.PublishGitHub) -and $?) {
    # The build wrote the published version into the module manifest through its version bindings.
    & $changelogScript
}
