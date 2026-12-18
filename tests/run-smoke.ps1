param([switch]$Browser, [string]$Binary)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$server = Join-Path $root 'server'
$dll = if ($Binary) { (Resolve-Path -LiteralPath $Binary).Path } else { Join-Path $server 'bin/Debug/net11.0/server.dll' }
$smoke = Join-Path $PSScriptRoot 'smoke.py'
$runId = [Guid]::NewGuid().ToString('N').Substring(0, 10)
$logs = Join-Path $server "obj/smoke-$runId"
New-Item -ItemType Directory -Path $logs | Out-Null

$env:ConnectionStrings__Portal = "Server=(localdb)\MSSQLLocalDB;Database=BpeSmoke_$runId;Integrated Security=true;Encrypt=true;TrustServerCertificate=true"
$env:Demo__Password = 'Aa1!' + [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
$env:ASPNETCORE_ENVIRONMENT = 'Production'
$env:Workflow__ReminderPollSeconds = '1'

function Invoke-PortalTask($task) {
    dotnet $dll $task
    if ($LASTEXITCODE -ne 0) { throw "$task failed." }
}

function Start-Portal($port, $name) {
    $output = Join-Path $logs "$name.log"
    $stderr = Join-Path $logs "$name.err.log"
    $process = Start-Process dotnet -ArgumentList @($dll, '--urls', "https://localhost:$port") -WorkingDirectory $server -WindowStyle Hidden -RedirectStandardOutput $output -RedirectStandardError $stderr -PassThru
    for ($attempt = 0; $attempt -lt 30; $attempt++) {
        if ($process.HasExited) { break }
        try {
            Invoke-WebRequest "https://localhost:$port/api/auth/csrf" -SkipCertificateCheck -TimeoutSec 1 | Out-Null
            return $process
        } catch { Start-Sleep -Milliseconds 250 }
    }
    if (!$process.HasExited) { Stop-Process -Id $process.Id }
    Get-Content $output,$stderr
    throw 'Smoke server failed to start.'
}

Invoke-PortalTask '--migrate'
Invoke-PortalTask '--seed-demo'
$instance = Start-Portal 7445 'normal'
try {
    $shell = Invoke-WebRequest 'https://localhost:7445/' -SkipCertificateCheck
    if ($shell.Content -notmatch 'portal-root') { throw 'Angular shell was not served.' }
    python $smoke 'https://localhost:7445'
    if ($LASTEXITCODE -ne 0) {
        Get-Content (Join-Path $logs 'normal.log') -Tail 15
        throw 'Workflow smoke test failed.'
    }
    if ($Browser) {
        node (Join-Path $PSScriptRoot 'browser-smoke.mjs') 'https://localhost:7445'
        if ($LASTEXITCODE -ne 0) { throw 'Browser smoke test failed.' }
    }
} finally {
    Stop-Process -Id $instance.Id -ErrorAction SilentlyContinue
    $instance.WaitForExit()
}

$instance = Start-Portal 7445 'restarted'
try {
    python $smoke 'https://localhost:7445' 'restart'
    if ($LASTEXITCODE -ne 0) { throw 'Restart test failed.' }
} finally {
    Stop-Process -Id $instance.Id -ErrorAction SilentlyContinue
    $instance.WaitForExit()
}

$env:ConnectionStrings__Portal = $env:ConnectionStrings__Portal.Replace('BpeSmoke_', 'BpeMissing_')
foreach ($mode in @('Production', 'Development')) {
    $env:ASPNETCORE_ENVIRONMENT = $mode
    $instance = Start-Portal 7445 $mode
    try {
        $trace = python $smoke 'https://localhost:7445' 'fault'
        if ($LASTEXITCODE -ne 0) { throw "Safe failure test failed in $mode." }
        $diagnostic = $null
        for ($attempt = 0; $attempt -lt 20 -and !$diagnostic; $attempt++) {
            $diagnostic = Get-Content (Join-Path $logs "$mode.log") | Select-String -SimpleMatch $trace
            if (!$diagnostic) { Start-Sleep -Milliseconds 150 }
        }
        if (!$diagnostic) { throw "Missing developer terminal correlation in $mode." }
        Write-Output "PASS safe unexpected failure and terminal trace in $mode"
    } finally {
        Stop-Process -Id $instance.Id -ErrorAction SilentlyContinue
        $instance.WaitForExit()
    }
}




