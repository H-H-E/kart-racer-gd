[CmdletBinding()]
param(
    [Parameter(Position = 0, Mandatory = $true)]
    [string]$SummaryPath,
    [string]$BudgetPath,
    [switch]$RequireEndless60
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$ProjectRoot = Split-Path -Parent $PSScriptRoot

if ([string]::IsNullOrWhiteSpace($BudgetPath)) {
    $BudgetPath = Join-Path $ProjectRoot "perf/budgets.json"
}

if (-not (Test-Path -LiteralPath $BudgetPath)) {
    throw "Perf budget file not found: $BudgetPath"
}

# A directory resolves to its newest summary so callers can point at the output folder.
if (Test-Path -LiteralPath $SummaryPath -PathType Container) {
    $latest = Get-ChildItem -LiteralPath $SummaryPath -Filter "*-summary.json" |
        Sort-Object -Property LastWriteTime -Descending |
        Select-Object -First 1
    if ($null -eq $latest) {
        throw "No *-summary.json found under $SummaryPath"
    }

    $SummaryPath = $latest.FullName
}

if (-not (Test-Path -LiteralPath $SummaryPath)) {
    throw "Perf summary not found: $SummaryPath"
}

$summary = Get-Content -LiteralPath $SummaryPath -Raw | ConvertFrom-Json
$budgets = Get-Content -LiteralPath $BudgetPath -Raw | ConvertFrom-Json

$scenario = [string]$summary.scenario
if ([string]::IsNullOrWhiteSpace($scenario)) {
    throw "Summary $SummaryPath has no scenario field."
}

if ($null -eq $summary.metrics -or $null -eq $summary.metrics.node_count) {
    throw "Summary $SummaryPath has no metrics.node_count to compare."
}

$observed = [double]$summary.metrics.node_count.p99
$entry = $budgets.scenarios.PSObject.Properties[$scenario]

# Keep CI structural. A few long stalls can hide behind a high average or
# even a good p99, so report the worst interval on every wall-clock run.
if ($summary.PSObject.Properties['frames_over_60hz'] -and $summary.samples -gt 0) {
    $frame = $summary.metrics.frame_ms
    $onTime = 1.0 - $summary.frames_over_60hz / [double]$summary.samples
    Write-Host ("60 Hz [{0}]  {1:P2} on time, {2} late of {3} frames, p95 {4:N2} ms, p99 {5:N2} ms, longest {6:N2} ms" -f
        $scenario, $onTime, $summary.frames_over_60hz, $summary.samples, $frame.p95, $frame.p99, $frame.max)
}

if ($RequireEndless60) {
    # The strict local check is separate from the machine-independent CI budget.
    if ($scenario -ne 'endless-six' -or $summary.display -eq 'headless' -or
        $summary.resolution -ne '(1280, 720)' -or $summary.metrics.draw_calls.min -le 0 -or
        $summary.intervals_without_draw -ne 0 -or
        -not $summary.steer -or $summary.measured_seconds -lt 60 -or
        $summary.measured_seconds -lt $summary.requested_seconds) {
        throw 'Expected a complete rendered 1280x720 endless-six drive of at least 60 seconds.'
    }
    if ($summary.minimum_live_rivals -ne 6 -or $summary.chunks_advanced -lt 10 -or
        $summary.finish_z - $summary.start_z -lt 800) {
        throw 'Insufficient load. Check live rivals and streamed distance in the trace.'
    }
    if ($summary.frames_over_60hz -ne 0 -or $summary.metrics.frame_ms.max -gt (1000.0 / 60)) {
        throw 'Missed the 60 Hz frame budget. Inspect the slow intervals in the frame CSV.'
    }
}

if ($null -eq $entry) {
    Write-Host "Perf budget: no entry for scenario $scenario, nothing to check."
    exit 0
}

$limit = [double]$entry.Value.node_count_max
$usedPercent = ($observed / $limit) * 100.0

Write-Host ("Perf budget [{0}]: node_count p99 {1:N0} against a limit of {2:N0} ({3:N1}% of budget)" -f $scenario, $observed, $limit, $usedPercent)

if ($observed -gt $limit) {
    Write-Host ("FAIL: node_count p99 {0:N0} exceeds the {1:N0} budget for {2}. The scene graph was re-inflated; check recent mesh or instancing work." -f $observed, $limit, $scenario)
    exit 1
}

Write-Host "Node count budget OK."
exit 0
