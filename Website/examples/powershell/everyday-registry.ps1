Import-Module ConsoleMonster
Enable-ConsoleFormatting

# An invented application key with typed values and two secrets; it is removed again at the end.
$key = 'HKCU:\Software\Contoso\Inventory'
$null = New-Item -Path $key -Force
$itemPropertyParameters = @{
    Path = $key
    Name = 'Endpoint'
    Value = 'https://inventory.contoso.example'
    PropertyType = 'String'
}
$null = New-ItemProperty @itemPropertyParameters
$null = New-ItemProperty -Path $key -Name RetryCount -Value 5 -PropertyType DWord
$null = New-ItemProperty -Path $key -Name ToolPaths -Value @('C:\Program Files\Contoso',
    'C:\Contoso\Missing') -PropertyType MultiString
$itemPropertyParameters = @{
    Path = $key
    Name = 'ApiToken'
    Value = 'example-only-not-a-real-token-4821'
    PropertyType = 'String'
}
$null = New-ItemProperty @itemPropertyParameters
$itemPropertyParameters = @{
    Path = $key
    Name = 'Database'
    Value = 'Server=sql01;Database=Inventory;User Id=app;Password=Example-Only-123'
    PropertyType = 'String'
}
$null = New-ItemProperty @itemPropertyParameters

# The key under its parent with its values as name, type and data; secrets are masked
Get-Item $key

# Every value of the key, titled with its path
Get-ItemProperty $key

# Environment variables are masked the same way
$env:CONTOSO_API_KEY = 'example0only0not0a0real0key0aZ9xQ2mB7nR4tW8yK3pL6'
$env:CONTOSO_REGION = 'westeurope'
Get-ChildItem Env:CONTOSO_*

Remove-Item -Path 'HKCU:\Software\Contoso' -Recurse
