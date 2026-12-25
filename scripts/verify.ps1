param(
    [string]$Configuration = 'Release',
    [switch]$SkipIntegration,
    [switch]$SkipAudit
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path

# Reads the line coverage of one assembly from the report the coverage collector wrote under $results.
function Get-LineCoverage([string]$results, [string]$assembly) {
    # TRX also copies attachments under <machine>/In; read the collector output, once.
    $reports = @(Get-ChildItem -LiteralPath $results -Directory | ForEach-Object {
        Get-ChildItem -LiteralPath $_.FullName -File -Filter coverage.cobertura.xml
    })
    if ($reports.Count -ne 1) { throw "Expected exactly one fresh coverage report in $results." }
    [xml]$report = Get-Content -Raw -LiteralPath $reports[0].FullName
    $package = @($report.coverage.packages.package | Where-Object name -eq $assembly)
    if ($package.Count -ne 1) { throw "The whole $assembly assembly must be present in coverage." }
    $rate = [double]::Parse($package[0].'line-rate', [Globalization.CultureInfo]::InvariantCulture)
    Copy-Item -LiteralPath $reports[0].FullName -Destination (Join-Path $root "evidence/coverage-$assembly.cobertura.xml")
    return [Math]::Round(100 * $rate, 2)
}

Push-Location $root
try {
    # Every run starts from an empty results folder, so a report of an earlier run is never taken for a fresh one.
    $run = Join-Path $root 'TestResults/verify'
    if (Test-Path -LiteralPath $run) { Remove-Item -LiteralPath $run -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $run, (Join-Path $root 'evidence') | Out-Null

    # This repository treats warnings as errors, so a NuGet advisory on any package stops the restore.
    # -SkipAudit turns the audit off for a run when the advisory is known and the package decision is still open.
    $audit = @()
    if ($SkipAudit) { $audit += '-p:NuGetAudit=false' }
    dotnet restore Vairas.Notifications.slnx --force @audit
    if ($LASTEXITCODE -ne 0) { throw 'Restore or NuGet audit failed.' }
    dotnet build Vairas.Notifications.slnx -c $Configuration --no-restore --nologo @audit
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

    # Unit tests need no Docker: Domain and Business have their own projects, the API project has a few of its own.
    dotnet test Vairas.Notifications.Domain.Tests -c $Configuration --no-build --no-restore --settings coverage.runsettings --collect:'XPlat Code Coverage' --logger 'trx;LogFileName=unit.trx' --results-directory (Join-Path $run 'domain')
    if ($LASTEXITCODE -ne 0) { throw 'Domain unit tests failed.' }
    dotnet test Vairas.Notifications.Business.Tests -c $Configuration --no-build --no-restore --settings coverage.runsettings --collect:'XPlat Code Coverage' --logger 'trx;LogFileName=unit.trx' --results-directory (Join-Path $run 'business')
    if ($LASTEXITCODE -ne 0) { throw 'Business unit tests failed.' }
    dotnet test Vairas.Notifications.Tests -c $Configuration --no-build --no-restore --filter 'TestCategory=Unit' --logger 'trx;LogFileName=unit.trx' --results-directory (Join-Path $run 'api-unit')
    if ($LASTEXITCODE -ne 0) { throw 'API unit tests failed.' }

    # Each layer is measured by its own unit tests: Domain by Domain.Tests, Business by Business.Tests.
    $metrics = [ordered]@{
        'Vairas.Notifications.Business' = Get-LineCoverage (Join-Path $run 'business') 'Vairas.Notifications.Business'
        'Vairas.Notifications.Domain'   = Get-LineCoverage (Join-Path $run 'domain') 'Vairas.Notifications.Domain'
    }
    foreach ($name in $metrics.Keys) {
        if ($metrics[$name] -lt 70) { throw "Unit coverage below 70% for ${name}: $($metrics[$name])" }
        Write-Output "Unit-test line coverage of ${name}: $($metrics[$name])%"
    }

    $integration = 'NOT RUN'
    if ($SkipIntegration) {
        Write-Output 'Integration tests NOT RUN: unit-only verification requested.'
    } else {
        # The API over HTTP with a PostgreSQL container. When the sources of the neighbour services lie next to this
        # repository, the run also starts all six services together and captures the examples of their events.
        dotnet test Vairas.Notifications.Tests -c $Configuration --no-build --no-restore --filter 'TestCategory=Integration' --logger 'trx;LogFileName=integration.trx' --results-directory (Join-Path $run 'integration')
        if ($LASTEXITCODE -ne 0) { throw 'PostgreSQL/HTTP integration tests failed.' }
        $integration = 'PASSED'
    }

    # The broker test needs the Service Bus emulator; scripts/test-broker.ps1 starts it and runs the test.
    @{
        verifiedAt      = (Get-Date).ToUniversalTime().ToString('o')
        unitCoverage    = $metrics
        postgres        = $integration
        brokerTransport = 'NOT RUN'
    } | ConvertTo-Json -Depth 6 | Set-Content -Encoding UTF8 (Join-Path $root 'evidence/verification-summary.json')
    Write-Output "Verification passed: $run"
} finally { Pop-Location }
