param(
    [int]$Minutes = 10,
    [int]$Seconds = 0,
    [int]$RequestsPerSecond = 5,
    [string]$BaseUrl = "http://localhost:5080"
)

$ErrorActionPreference = "Stop"

Add-Type -AssemblyName System.Net.Http

$client = [System.Net.Http.HttpClient]::new()
$client.BaseAddress = [Uri]$BaseUrl
$client.Timeout = [TimeSpan]::FromSeconds(10)

function Get-Json($path) {
    $response = $client.GetAsync($path).GetAwaiter().GetResult()
    try {
        if (-not $response.IsSuccessStatusCode) {
            throw "HTTP $([int]$response.StatusCode) for $path"
        }

        return $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
    }
    finally {
        $response.Dispose()
    }
}

$homeInfo = Get-Json "/api/home"
$homeId = $homeInfo.id
$statusPath = "/api/home/status?homeId=$homeId"

$duration = if ($Seconds -gt 0) {
    [TimeSpan]::FromSeconds($Seconds)
} else {
    [TimeSpan]::FromMinutes($Minutes)
}

# Warm up to exclude process startup, JIT and discovery from first-round latency.
for ($index = 0; $index -lt 20; $index++) {
    $null = Get-Json $statusPath
}

$deadline = (Get-Date).Add($duration)
$latencies = [System.Collections.Generic.List[double]]::new()
$errors = 0

$process = Get-Process HomeAI.Api -ErrorAction SilentlyContinue | Select-Object -First 1
$startMemory = if ($process) { $process.WorkingSet64 } else { 0 }
$startedAt = Get-Date

Write-Host "Soak start: base=$BaseUrl home=$homeId duration=$($duration.TotalMinutes.ToString('F2'))min rps=$RequestsPerSecond"

try {
    while ((Get-Date) -lt $deadline) {
        $cycle = [System.Diagnostics.Stopwatch]::StartNew()

        for ($index = 0; $index -lt $RequestsPerSecond; $index++) {
            $request = [System.Diagnostics.Stopwatch]::StartNew()

            try {
                $response = $client.GetAsync($statusPath).GetAwaiter().GetResult()
                try {
                    if ($response.IsSuccessStatusCode) {
                        $latencies.Add($request.Elapsed.TotalMilliseconds)
                    }
                    else {
                        $errors++
                    }
                }
                finally {
                    $response.Dispose()
                }
            }
            catch {
                $errors++
            }
        }

        $remaining = 1 - $cycle.Elapsed.TotalSeconds
        if ($remaining -gt 0) {
            Start-Sleep -Milliseconds ([int]($remaining * 1000))
        }
    }
}
finally {
    $elapsed = (Get-Date) - $startedAt
    $sorted = $latencies | Sort-Object
    $p95 = if ($sorted.Count -gt 0) {
        $sorted[[Math]::Max(0, [int][Math]::Ceiling($sorted.Count * 0.95) - 1)]
    }
    else {
        0
    }

    $process = Get-Process HomeAI.Api -ErrorAction SilentlyContinue | Select-Object -First 1
    $endMemory = if ($process) { $process.WorkingSet64 } else { 0 }
    $memoryDeltaMb = if ($startMemory -gt 0) { [Math]::Round(($endMemory - $startMemory) / 1MB, 2) } else { 0 }

    Write-Host "Soak done: requests=$($latencies.Count) errors=$errors elapsed=$($elapsed.TotalMinutes.ToString('F1'))min"
    Write-Host "Latency: avg=$([Math]::Round(($latencies | Measure-Object -Average).Average, 2))ms p95=$([Math]::Round($p95, 2))ms"
    Write-Host "Memory: start=$([Math]::Round($startMemory / 1MB, 2))MB end=$([Math]::Round($endMemory / 1MB, 2))MB delta=${memoryDeltaMb}MB"

    $client.Dispose()

    if ($errors -gt 0 -or $p95 -ge 100) {
        exit 1
    }
}
