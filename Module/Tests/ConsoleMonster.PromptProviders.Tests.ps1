Describe 'Shell prompt optional providers' {
    BeforeAll {
        . (Join-Path $PSScriptRoot 'Support/Invoke-TestChild.ps1')
        $script:Runtime = [Diagnostics.Process]::GetCurrentProcess().Path
        $script:Manifest = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../ConsoleMonster.psd1')).Replace("'", "''")
    }

    It 'accepts all optional providers and previews their samples without installing the prompt' {
        $scenario = @'
$ErrorActionPreference = 'Stop'
$env:CONSOLEMONSTER_MODE = 'interactive'
try {
Import-Module '__MANIFEST__' -Force
$original = (Get-Command prompt).ScriptBlock
$tools = 'dotnet', 'node', 'python', 'go', 'rust', 'java', 'ruby', 'terraform'
$other = 'kubectl', 'azure', 'aws', 'gcloud', 'docker', 'battery'
Set-ConsolePrompt -Preset Powerline -Left $tools -Right $other
$config = Get-ConsolePrompt
if (($config.Left -join ',') -cne ($tools -join ',') -or ($config.Right -join ',') -cne ($other -join ',')) {
    throw 'The preview configuration lost provider names or order.'
}
$preview = Show-ConsolePrompt -AsWidget -Width 360
$renderType = $preview.GetType().Assembly.GetType('ConsoleMonster.Canvas.RenderContext', $true)
$render = $renderType::new($preview.Context.Terminal, $preview.Context.Theme, $null, 0, [TimeSpan]::Zero)
$text = $preview.ToAnsi($render, 360)
foreach ($sample in @('.NET 10.0.100', 'Node v22.16.0', 'Python 3.13.4', 'Go 1.24.4', 'Rust 1.87.0', 'Java 21.0.2', 'Ruby 3.3.0', 'Terraform 1.9.5 (staging)',
        'K8s staging/ops', 'Azure Development', 'AWS staging', 'GCP example-project', 'Docker desktop-linux', 'Battery 19% discharging')) {
    if (!$text.Contains($sample)) { throw "Preview did not render '$sample'." }
}
if ($original.ToString() -cne (Get-Command prompt).ScriptBlock.ToString()) { throw 'Preview installed a prompt.' }
'PROVIDERS_PREVIEWED'
} catch { [Console]::WriteLine($_.ToString()); exit 1 }
'@
        $result = Invoke-TestChild -Runtime $script:Runtime -Script $scenario.Replace('__MANIFEST__', $script:Manifest)
        $LASTEXITCODE | Should -Be 0 -Because ($result -join ' ')
        ($result -join [Environment]::NewLine) | Should -Match 'PROVIDERS_PREVIEWED'
    }
}
