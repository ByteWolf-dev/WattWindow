# Runs the backend regression suite: unit tests plus end-to-end tests against throwaway
# PostgreSQL and Mosquitto containers (Testcontainers). Needs the .NET 10 SDK and a running Docker.
#
#   ./scripts/test-backend.ps1                       # everything
#   ./scripts/test-backend.ps1 -Filter RecoveryTests # one area, e.g. SecurityTests, ScheduledRunFlowTests
#   ./scripts/test-backend.ps1 -Repeat 2             # run twice to catch tests that depend on leftovers

param(
    [string]$Filter = "",
    [int]$Repeat = 1
)

$ErrorActionPreference = "Stop"
$solution = Join-Path $PSScriptRoot "..\WattWindowBackend\WattWindowBackend.slnx"
$results = Join-Path $PSScriptRoot "..\WattWindowBackend\TestResults"

docker info --format "{{.ServerVersion}}" *> $null
if ($LASTEXITCODE -ne 0) { throw "Docker is not running; the end-to-end tests need it." }

dotnet build $solution -nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$testArgs = @("test", $solution, "--no-build", "-nologo",
    "--logger", "trx", "--results-directory", $results)
if ($Filter) { $testArgs += @("--filter", "FullyQualifiedName~$Filter") }

for ($i = 1; $i -le $Repeat; $i++) {
    Write-Host "== Test run $i of $Repeat"
    dotnet @testArgs
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

# Testcontainers removes its containers when the test process ends; anything left is a cleanup bug.
Start-Sleep -Seconds 15
$left = docker ps -aq --filter "label=org.testcontainers=true"
if ($left) { throw "Test containers left behind: $left" }

Write-Host "All tests passed; no test containers left behind."
