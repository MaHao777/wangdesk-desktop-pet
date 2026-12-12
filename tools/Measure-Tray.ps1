param([Parameter(Mandatory)][string]$Exe, [int]$Seconds = 60, [int]$Warmup = 15)
$ErrorActionPreference = "Stop"
$p = Start-Process -FilePath (Resolve-Path $Exe).Path -PassThru
try {
    Start-Sleep -Seconds $Warmup
    $p.Refresh()
    $cpu = $p.TotalProcessorTime.TotalMilliseconds
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $samples = for ($i = 0; $i -lt $Seconds; $i++) {
        Start-Sleep -Seconds 1
        $p.Refresh()
        if ($p.HasExited) { throw "App exited with code $($p.ExitCode)" }
        [pscustomobject]@{ WS = $p.WorkingSet64; Private = $p.PrivateMemorySize64; Handles = $p.HandleCount }
    }
    [pscustomobject]@{
        Exe = $Exe
        CpuMsPerSecond = [math]::Round(($p.TotalProcessorTime.TotalMilliseconds - $cpu) / $timer.Elapsed.TotalSeconds, 3)
        WorkingSetMiB = [math]::Round(($samples | Measure-Object WS -Average).Average / 1MB, 2)
        PrivateMiB = [math]::Round(($samples | Measure-Object Private -Average).Average / 1MB, 2)
        Handles = $p.HandleCount
    }
} finally {
    if (!$p.HasExited) { $p.Kill(); $p.WaitForExit() }
    $p.Dispose()
}
