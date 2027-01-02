BeforeAll {
    Import-Module (Join-Path $PSScriptRoot '../ConsoleMonster.psd1') -Force
    . (Join-Path $PSScriptRoot 'Support/ConvertTo-TestEverydayText.ps1')
}

Describe 'Registry value views' -Skip:([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) {
    BeforeAll {
        # A throwaway key in the current user's hive with one value of each type; removed after the tests.
        $script:KeyName = 'ConsoleMonsterTest-' + [guid]::NewGuid().ToString('N')
        $script:KeyPath = 'HKCU:\Software\' + $script:KeyName
        $key = New-Item -Path $script:KeyPath -Force
        $key.SetValue('', '%SystemRoot%\Default', [Microsoft.Win32.RegistryValueKind]::ExpandString)
        $key.SetValue('Tools', '%SystemRoot%\Tools', [Microsoft.Win32.RegistryValueKind]::ExpandString)
        $key.SetValue('Path', ([Environment]::SystemDirectory + ';C:\missing-folder-example'))
        $key.SetValue('List', [string[]] ('first item', 'second item'), [Microsoft.Win32.RegistryValueKind]::MultiString)
        $key.SetValue('Flags', 255, [Microsoft.Win32.RegistryValueKind]::DWord)
        $key.SetValue('Large', [long] 4294967296, [Microsoft.Win32.RegistryValueKind]::QWord)
        $key.SetValue('Blob', [byte[]] (0xde, 0xad, 0xbe, 0xef), [Microsoft.Win32.RegistryValueKind]::Binary)
        $key.SetValue('ClientSecret', 'not-a-real-secret')
        # A token-shaped item among ordinary items: only that item is masked.
        $script:FakeToken = 'ghp_' + ('x' * 36)
        $key.SetValue('Feeds', [string[]] ($script:FakeToken, 'plain feed'), [Microsoft.Win32.RegistryValueKind]::MultiString)
        $key.Dispose()
        foreach ($name in 'One', 'Two', 'Three', 'Four') {
            $child = New-Item -Path (Join-Path $script:KeyPath $name)
            $child.SetValue('DisplayName', "Product $name")
            $child.SetValue('Version', '1.0')
            # A value named like the key column gets its own column.
            $child.SetValue('key', 'k-' + $name)
            $child.Dispose()
        }
    }
    AfterAll {
        Remove-Item -Path $script:KeyPath -Recurse -Force -ErrorAction SilentlyContinue
    }

    It 'lists Get-ItemProperty values with their types under the key path, without provider properties' {
        $text = Get-ItemProperty -Path $script:KeyPath | ConvertTo-TestEverydayText -Width 140
        ($text -split '\r?\n')[0] | Should -Be ('HKCU:\Software\' + $script:KeyName)
        $text | Should -Not -Match 'PSPath|PSParentPath|PSProvider|PSDrive'
        # The default value comes first.
        ($text -split '\r?\n')[4] | Should -Match '│ \(default\)\s+│ REG_EXPAND_SZ\s+│ %SystemRoot%\\Default'
        $text | Should -Match 'Tools\s+│ REG_EXPAND_SZ\s+│ %SystemRoot%\\Tools'
        $text | Should -Match ('→.' + [regex]::Escape([Environment]::ExpandEnvironmentVariables('%SystemRoot%\Tools')))
        $text | Should -Match 'Flags\s+│ REG_DWORD\s+│ 0x000000ff \(255\)'
        $text | Should -Match 'Large\s+│ REG_QWORD\s+│ 0x0000000100000000 \(4\D?294\D?967\D?296\)'
        $text | Should -Match 'Blob\s+│ REG_BINARY\s+│ de ad be ef \(4 bytes\)'
        $text | Should -Match 'List\s+│ REG_MULTI_SZ\s+│ first item\s+│'
        $text | Should -Match '│\s+│\s+│ second item\s+│'
        $text | Should -Match ('│ ' + [regex]::Escape([Environment]::SystemDirectory) + '\s+│')
        $text | Should -Match '│ C:\\missing-folder-example\s+│'
        $text | Should -Match 'ClientSecret\s+│ REG_SZ\s+│ \S+ \(masked, 17 chars\)'
        $text | Should -Not -Match 'not-a-real-secret'
        $text | Should -Match 'Feeds\s+│ REG_MULTI_SZ\s+│ \S+ \(masked, 40 chars\)'
        $text | Should -Match '│ plain feed\s+│'
        $text | Should -Match '9 values · 4 subkeys'
        $keyText = Get-Item -Path $script:KeyPath | ConvertTo-TestEverydayText -Width 160
        $keyText | Should -Match 'Feeds\s+REG_MULTI_SZ\s+\S+ \(masked, 40 chars\) \| plain feed'
        ($text + $keyText) | Should -Not -Match $script:FakeToken
    }

    It 'shows masked values when masking is turned off for the session or by the setting' {
        $ConsoleMaskSecrets = $false
        $session = Get-ItemProperty -Path $script:KeyPath | ConvertTo-TestEverydayText -Width 140
        Remove-Variable ConsoleMaskSecrets
        $env:CONSOLEMONSTER_SECRETS = 'shown'
        try {
            $setting = Get-ItemProperty -Path $script:KeyPath | ConvertTo-TestEverydayText -Width 140
        } finally { Remove-Item Env:CONSOLEMONSTER_SECRETS }
        $session | Should -Match 'ClientSecret\s+│ REG_SZ\s+│ not-a-real-secret'
        $setting | Should -Match 'ClientSecret\s+│ REG_SZ\s+│ not-a-real-secret'
    }

    It 'shows many keys as one table with a row per key under their parent' {
        $text = Get-ItemProperty -Path (Join-Path $script:KeyPath '*') | ConvertTo-TestEverydayText -Width 120
        ($text -split '\r?\n')[0] | Should -Be ('HKCU:\Software\' + $script:KeyName)
        $text | Should -Match 'Four\s+│ Product Four\s+│\s+1\.0\s+│ k-Four'
        $text | Should -Match 'Key\s+│ DisplayName\s+│ Version\s+│ key \(value\)'
        $text | Should -Match '4 keys · 3 value names'
    }

    It 'leaves the displayed Get-ItemProperty object and its secret values unchanged' {
        $item = Get-ItemProperty -Path $script:KeyPath
        $null = $item | ConvertTo-TestEverydayText
        $item.ClientSecret | Should -Be 'not-a-real-secret'
        $item.PSObject.Properties['PSPath'] | Should -Not -BeNullOrEmpty
        ($item | Select-Object -ExpandProperty Tools) | Should -Be ([Environment]::ExpandEnvironmentVariables('%SystemRoot%\Tools'))
    }
}
