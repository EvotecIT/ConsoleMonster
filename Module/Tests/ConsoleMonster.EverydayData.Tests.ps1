$everydayCases = foreach ($view in 'json-flat', 'json-nested', 'json-envelope', 'json-envelopes', 'json-budgets', 'json-records', 'json-empty-records', 'json-large', 'csv', 'csv-wide', 'command', 'command-grouped', 'module', 'history', 'ping', 'ip', 'dns-host') {
    foreach ($width in 96, 48) { @{ View = $view; Width = $width } }
}
$windowsNetworkCases = foreach ($view in 'dns-record', 'net-ip', 'net-adapter', 'net-connection') {
    foreach ($width in 96, 48) { @{ View = $view; Width = $width } }
}
BeforeAll {
    function Write-EverydaySetupFailure {
        param([System.Management.Automation.ErrorRecord] $SetupError)
        # Keep the original setup error visible even when Pester wraps a failed BeforeAll.
        Write-Host 'Everyday view setup failed:'
        Write-Host "ScriptStackTrace: $($setupError.ScriptStackTrace)"
        Write-Host "InvocationInfo.PositionMessage: $($setupError.InvocationInfo.PositionMessage)"
        $exception = $setupError.Exception
        $depth = 0
        while ($null -ne $exception) {
            Write-Host "Exception[$depth] type: $($exception.GetType().FullName)"
            Write-Host "Exception[$depth] message: $($exception.Message)"
            Write-Host "Exception[$depth] StackTrace: $($exception.StackTrace)"
            if ($exception -is [System.Management.Automation.RuntimeException] -and $null -ne $exception.ErrorRecord) {
                Write-Host "Exception[$depth] ScriptStackTrace: $($exception.ErrorRecord.ScriptStackTrace)"
                Write-Host "Exception[$depth] InvocationInfo.PositionMessage: $($exception.ErrorRecord.InvocationInfo.PositionMessage)"
            }
            $exception = $exception.InnerException
            $depth++
        }
    }
    try {
        Import-Module (Join-Path $PSScriptRoot '../ConsoleMonster.psd1') -Force
        . (Join-Path $PSScriptRoot 'Support/Get-EverydayViewSample.ps1')
        . (Join-Path $PSScriptRoot 'Support/ConvertTo-TestEverydayText.ps1')
    } catch {
        Write-EverydaySetupFailure -SetupError $_
        throw
    }
}
Describe 'Everyday structured data and discovery views' {
    BeforeAll {
        try {
            $script:SavedProfile = [ConsoleMonster.Terminal]::Profile
            $script:SavedCulture = [Threading.Thread]::CurrentThread.CurrentCulture
            $english = [cultureinfo]'en-US'
            [Threading.Thread]::CurrentThread.CurrentCulture = $english
            [ConsoleMonster.Terminal]::Profile = ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Capabilities.TerminalProfile'))::Fixed(96, 200).WithCulture($english).WithLanguage($english)
            [ConsoleMonster.Terminal]::Theme = [ConsoleMonster.Styling.Theme]::Dark
        } catch {
            Write-EverydaySetupFailure -SetupError $_
            throw
        }
    }
    AfterAll {
        Disable-ConsoleFormatting
        if ($null -ne $script:SavedProfile) {
            [ConsoleMonster.Terminal]::Profile = $script:SavedProfile
            # Back to the detected theme: assigning the old one would leave it chosen, and exports follow a chosen theme.
            Reset-ConsoleSetting Theme
            [Threading.Thread]::CurrentThread.CurrentCulture = $script:SavedCulture
        }
    }

    It 'renders <View> at <Width> columns like its golden frame' -ForEach $everydayCases {
        $text = Get-EverydayViewSample $View | ConvertTo-TestEverydayText -Width $Width
        $expected = [IO.File]::ReadAllText((Join-Path $PSScriptRoot "Golden/everyday/$View-$Width.txt"))
        $text.Replace("`r", '').TrimEnd() | Should -BeExactly $expected.Replace("`r", '').TrimEnd()
        @($text -split "`n" | Where-Object { ([ConsoleMonster.Terminal].Assembly.GetType('ConsoleMonster.Text.DisplayWidth'))::Measure($_) -gt $Width }).Count | Should -Be 0
    }

    It 'renders Windows <View> at <Width> columns like its golden frame' -ForEach $windowsNetworkCases -Skip:([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) {
        $text = Get-EverydayViewSample $View | ConvertTo-TestEverydayText -Width $Width
        $expected = [IO.File]::ReadAllText((Join-Path $PSScriptRoot "Golden/everyday/windows-$View-$Width.txt"))
        $text.Replace("`r", '').TrimEnd() | Should -BeExactly $expected.Replace("`r", '').TrimEnd()
    }

    It 'masks secret JSON fields in tables, records and inline objects while the objects keep their values' {
        $token = 'eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJleGFtcGxlIn0.c2lnbmF0dXJl'
        $rows = '[{"name":"alpha","access_token":"' + $token + '","count":2},{"name":"beta","access_token":"' + $token + '","count":3}]' | ConvertFrom-Json
        $record = '{"name":"gamma","password":"not-a-real-password","auth":{"client_secret":"not-a-real-secret","region":"eu"},"tokens":["' + $token + '","plain"]}' | ConvertFrom-Json
        $table = $rows | ConvertTo-TestEverydayText -Width 120
        $single = $record | ConvertTo-TestEverydayText -Width 120
        $table | Should -Match 'alpha\s+│\s+\S+ \(masked, 57 chars\)'
        $single | Should -Match 'password\s+\S+ \(masked, 19 chars\)'
        $single | Should -Match 'client_secret=\S+ \(masked, 17 chars\), region=eu'
        $single | Should -Match 'tokens\s+\S+ \(masked\)'
        ($table + $single) | Should -Not -Match 'eyJhbGci|not-a-real'
        $rows[0].access_token | Should -BeExactly $token
        $record.auth.client_secret | Should -BeExactly 'not-a-real-secret'
    }

    It 'masks <Shape> under a secret name and leaves other lists readable' -ForEach @(
        @{ Shape = 'a list'; Json = '{"passwords":["hidden-one","hidden-two"],"colours":["red","blue"]}'; Masked = 1 }
        @{ Shape = 'nested lists'; Json = '{"passwords":[["hidden-one"],["hidden-two","hidden-six"]],"colours":["red","blue"]}'; Masked = 1 }
        @{ Shape = 'a list in a nested object'; Json = '{"auth":{"passwords":["hidden-one","hidden-two"]},"colours":["red","blue"]}'; Masked = 1 }
        @{ Shape = 'lists in several records'; Json = '[{"id":1,"passwords":["hidden-one","hidden-two"],"colours":["red","blue"]},{"id":2,"passwords":["hidden-six"],"colours":["red","blue"]}]'; Masked = 2 }
        @{ Shape = 'a list of records'; Json = '{"id":1,"credentials":[{"user":"hidden-one","code":1},{"user":"hidden-two","code":2}],"colours":["red","blue"]}'; Masked = 1 }
        @{ Shape = 'an object'; Json = '{"id":1,"credential":{"user":"hidden-one","parts":[{"user":"hidden-two"}]},"colours":["red","blue"]}'; Masked = 1 }
        @{ Shape = 'lists in a nested table'; Json = '{"users":[{"id":1,"passwords":["hidden-one"]},{"id":2,"passwords":["hidden-two"]}],"colours":["red","blue"]}'; Masked = 2 }
    ) {
        $record = $Json | ConvertFrom-Json
        foreach ($text in @(($record | ConvertTo-TestEverydayText -Width 120), ($record | ConvertTo-TestEverydayText -Width 120 -ShowConsole))) {
            [regex]::Matches($text, '\(masked\)').Count | Should -Be $Masked
            $text | Should -Not -Match 'hidden'
            $text | Should -Match 'red, blue'
        }
    }

    It 'shows counts of tokens, also in a nested object, and masks a number under any other secret name' {
        $record = '{"model":"large","max_tokens":4096,"password":4711,"usage":{"total_tokens":120,"session_tokens":"hidden-one"}}' | ConvertFrom-Json
        foreach ($items in @(, $record), @($record, $record)) {
            foreach ($text in @(($items | ConvertTo-TestEverydayText -Width 160), ($items | ConvertTo-TestEverydayText -Width 160 -ShowConsole))) {
                $text | Should -Match '4,?096'
                $text | Should -Match 'total_tokens=120'
                $text | Should -Match '\(masked\)'
                $text | Should -Not -Match '4,?711|hidden'
            }
        }
    }

    It 'masks <Shape> under a secret name without reading it' -ForEach @(
        @{ Shape = 'a lazy sequence'; Set = { param($to) $to.passwords = [Linq.Enumerable]::Select([int[]](1, 2), [Func[int, string]] { param($n) $script:SecretReads++; "hidden-$n" }) } }
        @{ Shape = 'a set'; Set = { param($to) $to.passwords = [Collections.Generic.HashSet[string]]::new([string[]]('hidden-one', 'hidden-two')) } }
        @{ Shape = 'a dictionary'; Set = { param($to) $to.passwords = @{ first = 'hidden-one' } } }
    ) {
        $script:SecretReads = 0
        $record = [pscustomobject]@{ id = 7; passwords = $null; region = 'eu' }
        & $Set $record
        foreach ($items in @(, $record), @($record, $record), @(, @{ auth = $record }), @(, [pscustomobject]@{ auth = $record })) {
            foreach ($text in @(($items | ConvertTo-TestEverydayText -Width 120), ($items | ConvertTo-TestEverydayText -Width 120 -ShowConsole))) {
                $text | Should -Match '\(masked\)'
                $text | Should -Not -Match 'hidden'
            }
        }
        $script:SecretReads | Should -Be 0
    }

    It 'masks a single secret value in Show-Console and at the prompt, for <Shape>' -ForEach @(
        @{ Shape = 'a record'; Items = { [pscustomobject]@{ id = 7; password = 'hidden-one'; region = 'eu' } } }
        @{ Shape = 'a record that starts with the secret'; Items = { [pscustomobject]@{ password = 'hidden-one'; region = 'eu' } } }
        @{ Shape = 'several records'; Items = { [pscustomobject]@{ id = 7; password = 'hidden-one'; region = 'eu' }; [pscustomobject]@{ id = 8; password = 'hidden-two'; region = 'eu' } } }
        @{ Shape = 'a dictionary'; Items = { [ordered]@{ id = 7; password = 'hidden-one'; region = 'eu' } } }
        @{ Shape = 'several dictionaries'; Items = { [ordered]@{ id = 7; password = 'hidden-one'; region = 'eu' }; [ordered]@{ id = 8; password = 'hidden-two'; region = 'eu' } } }
        @{ Shape = 'text of several lines'; Items = { [pscustomobject]@{ id = 7; password = "hidden-one`nhidden`nhidden`nhidden`nhidden`nhidden"; region = 'eu' } } }
        @{ Shape = 'a value that only looks like a secret'; Items = { [pscustomobject]@{ id = 7; address = 'https://user:hidden-one@example.org/'; region = 'eu' } } }
    ) {
        $records = @(& $Items)
        $texts = @(($records | ConvertTo-TestEverydayText -Width 120 -ShowConsole), ($records | ConvertTo-TestEverydayText -Width 120))
        foreach ($text in $texts) {
            [regex]::Matches($text, '\(masked, \d+ chars\)').Count | Should -Be $records.Count
            $text | Should -Not -Match 'hidden'
            $text | Should -Match '\beu\b'
        }
        (@($records | ForEach-Object { $_.password; $_.address }) -join ' ') | Should -Match 'hidden-one'
    }

    It 'masks secrets inside a hashtable at the prompt, for <Shape>' -ForEach @(
        @{ Shape = 'a nested hashtable'; Masked = 1; Items = { @{ db = @{ token = 'hidden-one'; region = 'eu' } } } }
        @{ Shape = 'a list under a secret name'; Masked = 1; Items = { @{ auth = @{ passwords = 'hidden-one', 'hidden-two'; region = 'eu' } } } }
        @{ Shape = 'a list of hashtables'; Masked = 2; Items = { @{ users = @{ id = 1; password = 'hidden-one'; region = 'eu' }, @{ id = 2; password = 'hidden-two'; region = 'eu' } } } }
        @{ Shape = 'values beside a file'; Masked = 1; Items = { @{ db = @{ token = 'hidden-one'; file = Get-Item $PSHOME; region = 'eu' } } } }
        @{ Shape = 'several hashtables'; Masked = 2; Items = { @{ id = 1; db = @{ token = 'hidden-one'; region = 'eu' } }, @{ id = 2; db = @{ token = 'hidden-two'; region = 'eu' } } } }
    ) {
        $records = @(& $Items)
        $text = $records | ConvertTo-TestEverydayText -Width 160
        [regex]::Matches($text, '\u2022{6} \(masked(, 10 chars)?\)').Count | Should -Be $Masked
        $text | Should -Not -Match 'hidden'
        $text | Should -Match '\beu\b'
        $ConsoleMaskSecrets = $false
        ($records | ConvertTo-TestEverydayText -Width 160) | Should -Match 'hidden-one'
    }

    It 'keeps harmless values of a hashtable readable at the prompt' {
        $text = @{ PasswordLastSet = '2026-01-01'; auth = @{ token_type = 'bearer'; tokenPath = '/etc/app/token' } } | ConvertTo-TestEverydayText -Width 120
        foreach ($value in '2026-01-01', 'bearer', '/etc/app/token') { $text | Should -Match ([regex]::Escape($value)) }
        $text | Should -Not -Match 'masked'
    }

    It 'leaves names that only resemble a secret, explicit views and unmasked sessions readable in Show-Console' {
        $record = '{"id":7,"PasswordLastSet":"2026-01-01","token_type":"bearer","bypass":"open","tokenPath":"/etc/app/token","password":"shown-one"}' | ConvertFrom-Json
        $text = $record | ConvertTo-TestEverydayText -Width 120 -ShowConsole
        foreach ($value in '2026-01-01', 'bearer', 'open', '/etc/app/token') { $text | Should -Match ([regex]::Escape($value)) }
        $text | Should -Not -Match 'shown-one'
        ($record | Show-Console -View Json | Out-String) | Should -Match 'shown-one'
        $ConsoleMaskSecrets = $false
        ($record | Show-Console | Out-String) | Should -Match 'password\s+shown-one'
    }

    It 'keeps secrets out of headings, summaries and default display properties in Show-Console' {
        $large = [pscustomobject]@{ id = 7; auth = [pscustomobject]@{ password = 'hidden-one'; a = 1; b = 2; c = 3; d = 4; e = 5; f = 6 } }
        ($large | ConvertTo-TestEverydayText -Width 120 -ShowConsole) | Should -Match 'auth\s+7 fields'
        $selected = foreach ($id in 1, 2) {
            $item = [pscustomobject]@{ PSTypeName = 'ConsoleMonster.Tests.MaskedDisplaySet'; id = $id; password = 'hidden-one'; tokens = @('hidden-two', 'hidden-six'); settings = @{ secret = 'hidden-ten' }; other = 'not listed' }
            $set = [Management.Automation.PSPropertySet]::new('DefaultDisplayPropertySet', [string[]]('id', 'password', 'tokens', 'settings'))
            $item | Add-Member -MemberType MemberSet -Name PSStandardMembers -Value ([Management.Automation.PSMemberInfo[]]$set) -PassThru
        }
        foreach ($text in @(($selected[0] | ConvertTo-TestEverydayText -Width 160 -ShowConsole), ($selected | ConvertTo-TestEverydayText -Width 160 -ShowConsole))) {
            $text | Should -Match 'masked, 10 chars'
            $text | Should -Not -Match 'hidden|not listed'
        }
    }

    It 'expands nested <Shape> in Show-Console as the prompt does, with nested secrets masked' -ForEach @(
        @{ Shape = 'JSON'; Copies = 1 }
        @{ Shape = 'JSON records'; Copies = 2 }
        @{ Shape = 'dictionaries'; Copies = 1 }
    ) {
        $record = if ($Shape -eq 'dictionaries') {
            [ordered]@{ id = 7; user = [ordered]@{ name = 'x'; api_token = 'not-a-real-token' }; items = @([ordered]@{ sku = 'a-1'; qty = 1 }, [ordered]@{ sku = 'b-2'; qty = 2 }) }
        } else {
            '{"id":7,"user":{"name":"x","api_token":"not-a-real-token"},"items":[{"sku":"a-1","qty":1},{"sku":"b-2","qty":2}]}' | ConvertFrom-Json
        }
        $text = @($record) * $Copies | ConvertTo-TestEverydayText -ShowConsole
        [regex]::Matches($text, 'user\s+name=x, api_token=\S+ \(masked, 16 chars\)').Count | Should -Be $Copies
        [regex]::Matches($text, 'sku\s+│\s+qty').Count | Should -Be $Copies
        [regex]::Matches($text, 'b-2\s+│\s+2').Count | Should -Be $Copies
        $text | Should -Not -Match 'not-a-real|\+1 field|2 items'
    }

    It 'shows XML by element, attribute and text at the prompt and in Show-Console' {
        $xml = [xml]'<shop xmlns:p="urn:p"><name>Main</name><item id="1" p:kind="new">first</item><item id="2">second</item><empty/></shop>'
        $views = @{
            Document = $xml
            Element  = $xml.shop
            Repeated = $xml.shop.item
            One      = $xml.shop.item[0]
        }
        $text = @{}
        foreach ($name in $views.Keys) {
            $text[$name] = @(
                $views[$name] | ConvertTo-TestEverydayText
                $views[$name] | ConvertTo-TestEverydayText -ShowConsole
            )
            $text[$name].Count | Should -Be 2
        }
        foreach ($view in $text.Document + $text.Element) {
            $view | Should -Match '^shop\s'
            $view | Should -Match 'name\s+Main'
        }
        foreach ($view in $text.Document + $text.Element + $text.Repeated) {
            $view | Should -Match 'id\s+│\s+kind\s+│\s+#text'
            $view | Should -Match '1\s+│\s+new\s+│\s+first'
            $view | Should -Match '2\s+│\s+\S+\s+│\s+second'
        }
        foreach ($view in $text.One) {
            $view | Should -Match '^item\s'
            $view | Should -Match 'kind\s+new'
            $view | Should -Match '#text\s+first'
        }
        # The element's .NET members are not its data.
        $text.Values | ForEach-Object { $_ } | Should -Not -Match 'OuterXml|LocalName|NamespaceURI'
    }

    It 'masks the text of a secret XML element in every form' {
        $xml = [xml]'<root><auth><password><![CDATA[hunter2]]></password><user>x</user></auth><db><password type="plain">hunter2</password></db><api><password>hun<!-- c -->ter2</password></api><mail><password type="plain">hun<!-- c -->ter2</password></mail></root>'
        $record = [pscustomobject]@{ Name = 'config'; Xml = $xml.root.auth }
        $rows = $xml.SelectNodes('//password')
        $repeated = ([xml]'<auth><password>hunter2</password><password>hunter2</password><password type="plain">hunter2</password></auth>').auth
        $wrapped = [pscustomobject]@{ Name = 'config'; Xml = $repeated }
        foreach ($value in $record, $repeated, $wrapped, $xml, $xml.root.auth, $xml.root.db, $xml.root.db.password, $xml.root.api, $xml.root.mail, $xml.root.mail.password, @($rows)) {
            foreach ($text in ($value | ConvertTo-TestEverydayText), ($value | ConvertTo-TestEverydayText -ShowConsole)) {
                $text | Should -Match 'masked'
                $text | Should -Not -Match 'hunter2|ter2'
            }
        }
        $xml.root.auth.password.'#cdata-section' | Should -BeExactly 'hunter2'
    }

    It 'masks a secret XML element with a namespace prefix and keeps the prefix in its title' {
        # "pass" is a secret only as a whole name.
        $element = ([xml]'<r xmlns:p="urn:p"><p:pass type="plain">hunter2</p:pass></r>').r
        foreach ($value in $element, $element.pass, @($element.pass, $element.pass)) {
            foreach ($text in ($value | ConvertTo-TestEverydayText), ($value | ConvertTo-TestEverydayText -ShowConsole)) {
                $text | Should -Match 'masked'
                $text | Should -Not -Match 'hunter2'
            }
        }
        $element.pass | ConvertTo-TestEverydayText | Should -Match 'p:pass'
    }

    It 'masks a value by its own spelling of the name in <Shape>' -ForEach @(
        # "pass" names a password; "Pass" is also a column of test results.
        @{ Shape = 'an XML element with both spellings'; Value = { ([xml]'<r><a><Pass>12</Pass><pass>hunter2</pass></a></r>').r.a } }
        @{ Shape = 'XML elements spelled differently'; Value = { ([xml]'<r><a><Pass>12</Pass></a><a><pass>hunter2</pass></a></r>').r.a } }
        @{ Shape = 'records spelled differently'; Value = { [pscustomobject]@{ Pass = '12'; Child = @{ a = 1 } }, [pscustomobject]@{ pass = 'hunter2'; Child = @{ a = 1 } } } }
    ) {
        $items = @(& $Value)
        foreach ($text in ($items | ConvertTo-TestEverydayText), ($items | ConvertTo-TestEverydayText -ShowConsole)) {
            $text | Should -Match '\b12\b'
            $text | Should -Match 'masked'
            $text | Should -Not -Match 'hunter2'
        }
    }

    It 'masks a token split by <Split> in an XML element' -ForEach @(
        @{ Split = 'a comment'; Text = '{0}<!-- c -->{1}' }
        @{ Split = 'a CDATA section'; Text = '{0}<![CDATA[{1}]]>' }
        @{ Split = 'a child element'; Text = '{0}<br/>{1}' }
    ) {
        $start, $end = 'ghp_a1B2c3D4', 'e5F6g7H8i9J0k1L2m3N4o5P6'
        foreach ($attribute in '', ' x="1"') {
            $element = ([xml]"<root><value$attribute>$($Text -f $start, $end)</value></root>").root
            foreach ($shown in ($element | ConvertTo-TestEverydayText), ($element | ConvertTo-TestEverydayText -ShowConsole)) {
                $shown | Should -Match 'masked'
                $shown | Should -Not -Match 'a1B2|e5F6'
            }
        }
    }

    It 'shows a nested object through its registered shaper in <Count> <Shape>' -ForEach @(
        @{ Count = 1; Shape = 'record(s)'; Expected = 'replacement'; Record = { param($child) [pscustomobject]@{ Name = 'row'; Child = $child } } }
        @{ Count = 2; Shape = 'record(s)'; Expected = 'replacement'; Record = { param($child) [pscustomobject]@{ Name = 'row'; Child = $child } } }
        # A single record sums up a dictionary that holds such an object; a table cell lists its fields.
        @{ Count = 1; Shape = 'dictionaries, one level deeper'; Expected = 'Child\s+1 field'; Record = { param($child) [ordered]@{ Name = 'row'; Child = [ordered]@{ Leaf = $child } } } }
        @{ Count = 2; Shape = 'dictionaries, one level deeper'; Expected = 'replacement'; Record = { param($child) [ordered]@{ Name = 'row'; Child = [ordered]@{ Leaf = $child } } } }
    ) {
        $records = @(1..$Count | ForEach-Object { & $Record ([pscustomobject]@{ PSTypeName = 'Test.Shaped'; Original = 'unshaped' }) })
        try {
            Register-ConsoleView -TypeName Test.Shaped -Shaper { [ordered]@{ Label = 'replacement' } }
            $text = $records | ConvertTo-TestEverydayText -ShowConsole
            $text | Should -Match $Expected
            $text | Should -Not -Match 'unshaped'
        } finally { Unregister-ConsoleView -TypeName Test.Shaped }
    }

    It 'shows a nested raw hashtable through its registered shaper for <Count> record(s)' -ForEach @(@{ Count = 1 }, @{ Count = 2 }) {
        $records = @(1..$Count | ForEach-Object { [pscustomobject]@{ Name = 'row'; Child = @{ Original = 'unshaped' } } })
        try {
            Register-ConsoleView -TypeName System.Collections.Hashtable -Shaper { [ordered]@{ Label = 'replacement' } }
            $text = $records | ConvertTo-TestEverydayText -ShowConsole
            $text | Should -Match 'replacement'
            $text | Should -Not -Match 'unshaped'
        } finally { Unregister-ConsoleView -TypeName System.Collections.Hashtable }
    }

    It 'shows every field once when <Case>' -ForEach @(
        @{ Case = 'a later record has two other spellings'; Rows = @('code'), @('Code', 'CODE'); Expected = 'code1', 'Code2', 'CODE2' }
        @{ Case = 'a later record has a third spelling'; Rows = @('code', 'Code'), @('CODE'); Expected = 'code1', 'Code1', 'CODE2' }
        @{ Case = 'the other spelling is past the column limit'; Rows = @(@('code') + (1..22 | ForEach-Object { "f$_" })), @('code', 'Code'), @('Code'); Expected = 'code1', 'code2', 'Code3' }
    ) {
        $number = 0
        $records = foreach ($names in $Rows) {
            $number++
            $record = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
            foreach ($name in $names) { $record[$name] = "$name$number" }
            $record['auth'] = @{ region = 'eu' }
            $record
        }
        $text = $records | ConvertTo-TestEverydayText -ShowConsole
        foreach ($value in $Expected) { [regex]::Matches($text, "\b$value\b").Count | Should -Be 1 -Because "$value is one field in`n$text" }
    }

    It 'shows only the default display properties of <Count> record(s) with nested data outside them' -ForEach @(@{ Count = 1 }, @{ Count = 2 }) {
        $records = foreach ($number in 1..$Count) {
            $record = [pscustomobject]@{ Name = "row$number"; Status = 'ok'; Internal = @{ Region = 'eu' } }
            $set = [Management.Automation.PSPropertySet]::new('DefaultDisplayPropertySet', [string[]] ('Name', 'Status'))
            $record | Add-Member -MemberType MemberSet -Name PSStandardMembers -Value ([Management.Automation.PSMemberInfo[]] @($set)) -PassThru
        }
        $text = $records | ConvertTo-TestEverydayText -ShowConsole
        $text | Should -Match 'row1'
        $text | Should -Not -Match 'Internal|Region'
    }

    It 'does not show fields outside the default display properties of <Shape>' -ForEach @(
        @{ Shape = 'a nested object'; Wrap = { param($child) $child } }
        @{ Shape = 'an object two levels down'; Wrap = { param($child) @{ Inner = $child } } }
        @{ Shape = 'an object in a list'; Wrap = { param($child) , @($child, $child) } }
    ) {
        $records = foreach ($number in 1..2) {
            $child = [pscustomobject]@{ Name = 'child'; Internal = 'hidden' }
            $set = [Management.Automation.PSPropertySet]::new('DefaultDisplayPropertySet', [string[]] 'Name')
            $child | Add-Member -MemberType MemberSet -Name PSStandardMembers -Value ([Management.Automation.PSMemberInfo[]] @($set))
            [pscustomobject]@{ Name = "row$number"; Child = (& $Wrap $child) }
        }
        foreach ($text in ($records | ConvertTo-TestEverydayText -ShowConsole), ($records[0] | ConvertTo-TestEverydayText -ShowConsole)) {
            $text | Should -Match 'row1'
            $text | Should -Match 'Child'
            $text | Should -Not -Match 'hidden'
        }
    }

    It 'shows plain values through their registered shaper beside nested data, <Where>' -ForEach @(
        @{ Where = 'in a field'; Record = { [pscustomobject]@{ Number = 42; Child = @{ Region = 'eu' } } } }
        @{ Where = 'in the nested object'; Record = { [pscustomobject]@{ Name = 'row'; Child = @{ Number = 42 } } } }
    ) {
        $records = (& $Record), (& $Record)
        try {
            Register-ConsoleView -TypeName System.Int32 -Shaper { 'replacement' }
            $text = $records | ConvertTo-TestEverydayText -ShowConsole
            $text | Should -Match 'replacement'
            $text | Should -Not -Match '42'
        } finally { Unregister-ConsoleView -TypeName System.Int32 }
    }

    It 'keeps keys that differ only by case and still joins names spelled differently per record' {
        $records = foreach ($row in 1..3) {
            $record = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
            if ($row -ne 2) { $record['code'] = "lower$row" }
            if ($row -ne 1) { $record['Code'] = "upper$row" }
            $record[$(if ($row -eq 1) { 'state' } else { 'State' })] = "state$row"
            $record['auth'] = @{ region = 'eu' }
            $record
        }
        $text = $records | ConvertTo-TestEverydayText -ShowConsole
        $text | Should -MatchExactly 'code\W+state\W+auth\W+Code\W'
        $text | Should -Match 'lower1\W+state1\W+region=eu\W+\n'
        $text | Should -Match '│ \W+state2\W+region=eu\W+upper2'
        $text | Should -Match 'lower3\W+state3\W+region=eu\W+upper3'
    }

    It 'shows the requested title above <Shape>' -ForEach @(
        @{ Shape = 'an XML element'; Value = { ([xml]'<root><value>1</value></root>').root }; Expected = '^Configuration\s+root\s+value\s+1$' }
        @{ Shape = 'an XML document'; Value = { [xml]'<root><value>1</value></root>' }; Expected = '^Configuration\s+root\s+value=1$' }
        @{ Shape = 'several XML elements'; Value = { ([xml]'<r><a><b x="1"/><b x="2"/></a><a><b x="3"/><b x="4"/></a></r>').r.a }; Expected = '^Configuration\s+a\s+b\s' }
    ) {
        $text = & $Value | ConvertTo-TestEverydayText -ShowConsole -Title 'Configuration'
        $text | Should -Match $Expected
        [regex]::Matches($text, 'Configuration').Count | Should -Be 1
    }

    It 'does not run script properties of records shown by their own view' {
        $global:cmGetterRuns = 0
        $records = 1..3 | ForEach-Object {
            $record = [pscustomobject]@{ PSTypeName = 'Test.OwnView'; Name = "row$_"; Child = [pscustomobject]@{ A = 1 } }
            $record | Add-Member ScriptProperty Expensive { $global:cmGetterRuns++; 'read' } -PassThru
        }
        try {
            Register-ConsoleView -TypeName Test.OwnView -Property Name
            $records | ConvertTo-TestEverydayText -ShowConsole | Should -Match 'row3'
            $global:cmGetterRuns | Should -Be 0
        } finally {
            Unregister-ConsoleView -TypeName Test.OwnView
            Remove-Variable cmGetterRuns -Scope Global
        }
    }

    It 'keeps CSV values strings, preserves header order and aligns numeric and date text without converting it' {
        $rows = @(Get-EverydayViewSample csv)
        $text = $rows | ConvertTo-TestEverydayText -Width 96
        $text | Should -Match 'Name.*Count.*Cost.*When.*Notes'
        $text | Should -Match '0012'
        $text | Should -Match '12.50'
        $rows[0].Count | Should -BeOfType ([string])
        $rows[0].Count | Should -BeExactly '0012'
        $rows | ConvertTo-Csv -NoTypeInformation | Select-Object -First 1 | Should -BeExactly '"Name","Count","Cost","When","Notes"'
    }

    It 'bounds nested data without visiting nested getters or changing object identity' {
        $nested = [pscustomobject]@{ Name = 'api-01' }
        $nested | Add-Member ScriptProperty Dangerous { throw 'Nested getter must not run' }
        $row = [pscustomobject]@{ Name = 'payload'; Child = $nested; Array = 1..100 }
        $row | ConvertTo-TestEverydayText | Should -Match '\+94 more'
        $row | ConvertTo-TestEverydayText | Should -Match 'Name=api-01'
        [object]::ReferenceEquals($row.Child, $nested) | Should -BeTrue
        ($row | ConvertTo-TestEverydayText) | Should -Not -Match 'Dangerous|@\{'
    }

    It 'reports omitted rows and fields and retains the first columns in source order' {
        Get-EverydayViewSample json-large | ConvertTo-TestEverydayText | Should -Match '\+3 more rows'
        $row = [pscustomobject]@{}
        1..27 | ForEach-Object { $row | Add-Member NoteProperty "Field$_" $_ }
        $text = $row | ConvertTo-TestEverydayText
        $text | Should -Match '\+3 more fields'
        $text | Should -Not -Match 'Field25'
    }

    It 'lets a user view override the structured default and restores the default after removal' {
        try {
            Register-ConsoleView -TypeName System.Management.Automation.PSCustomObject -Property @{ Label = 'Custom'; Expression = { 'chosen' } }
            Get-EverydayViewSample json-flat | ConvertTo-TestEverydayText | Should -Match 'Custom'
        } finally {
            Unregister-ConsoleView -TypeName System.Management.Automation.PSCustomObject
        }
        Get-EverydayViewSample json-flat | ConvertTo-TestEverydayText | Should -Match 'Count'
    }

    It 'keeps a sparse record visible when only its key has a value' {
        $row = [pscustomobject]@{ Name = 'api-01'; Owner = $null; Note = $null }
        foreach ($width in 96, 48) {
            $row | ConvertTo-TestEverydayText -Width $width | Should -Match 'api-01'
        }
    }

    It 'honours custom view properties even when its group matches the structured built-in' {
        try {
            Register-ConsoleView -TypeName System.Management.Automation.PSCustomObject -Group StructuredData -Property @{ Label = 'Chosen'; Expression = 'Name' }
            $text = Get-EverydayViewSample json-large | ConvertTo-TestEverydayText -Width 96
            $text | Should -Match 'Chosen'
            $text | Should -Match 'api-53'
            $text | Should -Not -Match '\+3 more rows'
        } finally {
            Unregister-ConsoleView -TypeName System.Management.Automation.PSCustomObject
        }
    }

    It 'keeps unnamed envelope labels and chooses a name field without reordering columns' {
        $text = Get-EverydayViewSample json-envelope | ConvertTo-TestEverydayText -Width 96
        $text | Should -Match 'Total\s+3'
        $text | Should -Match 'Items'
        $text | Should -Match 'api-01'
        $text | Should -Match 'worker-01'
        $text | Should -Not -Match '3 items'
        $row = [pscustomobject]@{ Count = '0012'; Name = 'api-01'; Region = 'west' }
        $record = $row | ConvertTo-TestEverydayText -Width 48
        $record | Should -Match 'api-01'
        $record | Should -Match 'Count\s+0012'
        $row.PSObject.Properties.Name -join ',' | Should -BeExactly 'Count,Name,Region'
    }

    It 'shows small nested values and bounds deep objects and large arrays without losing omission hints' {
        $text = Get-EverydayViewSample json-nested | ConvertTo-TestEverydayText -Width 96
        $text | Should -Match 'Region=west'
        $text | Should -Match 'Count=3'
        $text | Should -Match 'blue, ready'
        $text | Should -Match 'dns'
        $text | Should -Match 'http'
        $text | Should -Match '\(none\)'
        $limited = Get-EverydayViewSample json-budgets | ConvertTo-TestEverydayText -Width 96
        $limited | Should -Match 'tag-1, tag-2'
        $limited | Should -Match '\+4 more'
        $limited | Should -Match '6 keys'
        $limited | Should -Match 'check-5'
        $limited | Should -Match '\+3 more rows'
        $limited | Should -Not -Match 'tag-7|check-6|A=1'
        [pscustomobject]@{} | ConvertTo-TestEverydayText | Should -Match '\(none\)'
    }

    It 'handles cycles and several envelope tables within one display budget without mutating them' {
        $cycle = [pscustomobject]@{ Name = 'loop' }
        $cycle | Add-Member NoteProperty Self $cycle
        $text = [pscustomobject]@{ Name = 'payload'; Cycle = $cycle } | ConvertTo-TestEverydayText
        $text | Should -Match 'keys'
        [object]::ReferenceEquals($cycle, $cycle.Self) | Should -BeTrue
        $payload = [pscustomobject]@{ Total = 36 }
        foreach ($group in 1..6) {
            $rows = @(1..6 | ForEach-Object { [pscustomobject]@{ Name = "group-$group-row-$_"; Ready = $true } })
            $payload | Add-Member NoteProperty "Group$group" $rows
        }
        $text = $payload | ConvertTo-TestEverydayText -Width 96
        $text | Should -Match 'group-5-row-4'
        $text | Should -Not -Match 'group-5-row-5|group-6-row-1'
        $text | Should -Match '6 items'
        $payload.Group6.Count | Should -Be 6
    }

    It 'reads selected columns even when a later root or nested row declares them beyond its first fields' {
        $one = [pscustomobject]@{ Name = 'one' }
        $two = [pscustomobject]@{}
        1..24 | ForEach-Object { $two | Add-Member NoteProperty "p$_" $_ }
        $two | Add-Member NoteProperty Name 'two'
        $text = @($one, $two) | ConvertTo-TestEverydayText -Width 96
        $text | Should -Match '\btwo\b'
        $text | Should -Match '\+1 more field'
        $text | Should -Not -Match '\+2 more fields'
        $nested = [pscustomobject]@{ Total = 2; Items = @($one, $two) } | ConvertTo-TestEverydayText -Width 96
        $nested | Should -Match '\btwo\b'
        $two.Name | Should -BeExactly 'two'
        $dictionary = [ordered]@{}
        1..24 | ForEach-Object { $dictionary["p$_"] = $_ }
        $dictionary['Name'] = 'dictionary-row'
        $envelope = [pscustomobject]@{ Items = @([ordered]@{ Name = 'one' }, $dictionary) }
        $envelope | ConvertTo-TestEverydayText -Width 96 | Should -Match 'dictionary-row'
    }

    It 'bounds large multiline text in expanded records and keeps the complete original value' {
        $message = 'body line' + ("`ncontinued body" * 10000)
        $payload = [pscustomobject]@{ Name = 'payload'; Message = $message; Settings = [pscustomobject]@{ Region = 'west' } }
        foreach ($width in 96, 48) {
            $text = $payload | ConvertTo-TestEverydayText -Width $width
            $text | Should -Match 'body line'
            $text | Should -Match '…'
            $text.Length | Should -BeLessThan 2000
            ($text -split "`n").Count | Should -BeLessThan 30
        }
        $payload.Message | Should -BeExactly $message
    }

    It 'shows empty root and nested record rows explicitly instead of creating a zero-column table' {
        foreach ($json in '[{},{}]', '[{}, {"Name":"api-01"}]', '{"Items":[{}]}', '{"Items":[{}, {"Name":"api-01"}]}') {
            $text = $json | ConvertFrom-Json | ConvertTo-TestEverydayText -Width 48
            $text | Should -Match '\(none\)'
            $text | Should -Not -Match 'outside the bounds|error:'
        }
    }

    It 'shows readable network labels while preserving the failure marks and omitting failure latency' {
        $text = Get-EverydayViewSample ping | ConvertTo-TestEverydayText -Width 120
        $text | Should -Match 'Timed out'
        $text | Should -Match 'Host unreachable'
        $text | Should -Not -Match 'TimedOut|DestinationHostUnreachable'
        $failed = ($text -split "`n" | Where-Object { $_ -match 'Timed out' }) -join "`n"
        $failed | Should -Not -Match '\b12\b'
        $addresses = Get-EverydayViewSample ip | ConvertTo-TestEverydayText
        $addresses | Should -Match 'IPv4'
        $addresses | Should -Match 'IPv6'
        $addresses | Should -Not -Match 'InterNetwork'
    }

    It 'puts a repeated module name only in its group header and preserves user and system path origins' {
        $text = Get-EverydayViewSample module | ConvertTo-TestEverydayText -Width 160
        $text | Should -Not -Match 'Name\s+\S\s+Version'
        $text | Should -Match 'Demo.Inventory'
        $text | Should -Match 'System /opt/'
        $text | Should -Match 'User ~/'
        $text | Should -Match '2.1.0'
        $module = [pscustomobject]@{ Name = 'Local.Tools'; Version = [version]'1.0.0'; ModuleType = 'Script'; ExportedCommands = @{}; Path = (Join-Path $HOME 'Documents/PowerShell/Modules/Local.Tools/Local.Tools.psm1') }
        $module.PSObject.TypeNames.Insert(0, 'System.Management.Automation.PSModuleInfo')
        $module | ConvertTo-TestEverydayText -Width 160 | Should -Match 'User ~[/\\]Documents'
    }

    It 'keeps capture, Select-Object, Export-Csv and native format records unchanged when enabled' {
        $rows = @(Get-EverydayViewSample csv)
        $native = $rows | Out-String -Width 96
        try {
            Enable-ConsoleFormatting -Include Output -Exclude FormatCommands, Errors, Streams, ReadLine
            $captured = @($rows | Select-Object -First 2)
            [object]::ReferenceEquals($rows[0], $captured[0]) | Should -BeTrue
            $rows | Select-Object Name, Count | Export-Csv (Join-Path $TestDrive 'rows.csv') -NoTypeInformation
            $imported = Import-Csv (Join-Path $TestDrive 'rows.csv')
            $imported[0].Count | Should -BeExactly '0012'
            ($rows | Out-String -Width 96) | Should -BeExactly $native
            @($rows | Microsoft.PowerShell.Utility\Format-Table)[0].GetType().Name | Should -Be 'FormatStartData'
        } finally { Disable-ConsoleFormatting }
    }

    It 'draws Compare-Object results as a comparison of removed, added and equal items' {
        $before = @([pscustomobject]@{ Name = 'web01'; Port = 80 }, [pscustomobject]@{ Name = 'sql01'; Port = 1433 })
        $after = @([pscustomobject]@{ Name = 'web01'; Port = 443 }, [pscustomobject]@{ Name = 'sql01'; Port = 1433 })
        $results = @(Compare-Object $before $after -Property Name, Port -IncludeEqual)
        $text = $results | ConvertTo-TestEverydayText -Width 96
        $text | Should -Match '\+1 added\s+-1 removed\s+~0 changed\s+1 unchanged'
        $text | Should -Match '- │ web01 │ Port\s+│\s+80 │\s+│'
        $text | Should -Match '\+ │ web01 │ Port\s+│\s+│\s+443 │'
        $text | Should -Match '= │ sql01'
    }

    It 'uses actual command and module objects through their registrations' {
        $command = Get-Command Get-Date | ConvertTo-TestEverydayText
        $command | Should -Match '\[Cmdlet\]'
        $command | Should -Match 'Get-Date'
        Get-Module Microsoft.PowerShell.Utility | ConvertTo-TestEverydayText | Should -Match 'Commands'
    }

    It 'reads only fields supplied by DNS and ICMP result variants under strict mode' -Skip:([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) {
        $dns = [pscustomobject]@{ Name = 'example.test'; Type = 'MX'; TTL = 300; Preference = 10; NameExchange = 'mail.example.test' }
        $dns.PSObject.TypeNames.Insert(0, 'Microsoft.DnsClient.Commands.DnsRecord_MX')
        $connection = [pscustomobject]@{ ComputerName = 'api.example.test'; RemoteAddress = '192.0.2.10'; InterfaceAlias = 'Ethernet'; PingSucceeded = $true }
        $connection.PSObject.TypeNames.Insert(0, 'TestNetConnectionResult')
        $text = & {
            Set-StrictMode -Version Latest
            $dns | ConvertTo-TestEverydayText -Width 96
            $connection | ConvertTo-TestEverydayText -Width 96
        }
        ($text -join "`n") | Should -Match '10 mail.example.test'
        ($text -join "`n") | Should -Match 'Success'
        ($text -join "`n") | Should -Not -Match 'cannot be found|error:'
    }

    It 'does not register Windows network views on Unix' -Skip:([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT) {
        $text = Get-EverydayViewSample net-ip | New-ConsoleTable  | Export-ConsoleFrame -Format Text
        $text | Should -Match 'PrefixLength'
        $text | Should -Not -Match '(?m)^\s*Prefix\s'
    }
}
