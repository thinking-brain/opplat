<#
Maps online-store hostnames to 127.0.0.1 in the Windows hosts file so that
http://<tenant>.shop.opplat.local:3200 works in local development.
Usage: .\scripts\add-local-store-hosts.ps1 company1 [other-tenant ...]
Self-elevates (UAC prompt) when not run as administrator.
#>
param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]] $Tenants = @('company1')
)

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    $argList = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $PSCommandPath) + $Tenants
    Start-Process powershell -Verb RunAs -Wait -ArgumentList $argList
    return
}

$hostsFile = Join-Path $env:SystemRoot 'System32\drivers\etc\hosts'
$existing = Get-Content $hostsFile
$wanted = @('stores.opplat.local') + ($Tenants | ForEach-Object { "$_.shop.opplat.local" })

foreach ($name in $wanted) {
    if ($existing -match "^\s*127\.0\.0\.1\s+$([regex]::Escape($name))\s*$") { continue }
    Add-Content -Path $hostsFile -Value "127.0.0.1 $name"
    Write-Host "Added $name"
}
ipconfig /flushdns | Out-Null
Write-Host "Done. Open http://$($Tenants[0]).shop.opplat.local:3200"
