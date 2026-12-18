$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$envPath = Join-Path $repo '.env'
if (Test-Path -LiteralPath $envPath) {
    Write-Output 'The existing .env file was preserved.'
    return
}
function New-DemoSecret {
    $bytes = New-Object byte[] 24
    $generator = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $generator.GetBytes($bytes) } finally { $generator.Dispose() }
    'Aa1!' + [BitConverter]::ToString($bytes).Replace('-', '')
}
$lines = @("SQL_ADMIN_PASSWORD=$(New-DemoSecret)", "DEMO_PASSWORD=$(New-DemoSecret)", "PORTAL_PORT=7448")
[IO.File]::WriteAllLines($envPath, $lines)
Write-Output 'Created .env. Read DEMO_PASSWORD there when signing in.'
