# Measures a process's idle cost: CPU %, GPU % (sum of its GPU engines), and memory. (M0 spike C)
param([Parameter(Mandatory)][int]$TargetPid, [int]$Seconds = 30)
$p = Get-Process -Id $TargetPid -ErrorAction Stop
$cores = [Environment]::ProcessorCount
$cpu0 = $p.TotalProcessorTime.TotalSeconds; $t0 = Get-Date
$gpuSamples = @()
$counterPath = "\GPU Engine(pid_$($TargetPid)_*)\Utilization Percentage"
for ($i = 0; $i -lt $Seconds; $i++) {
  try {
    $s = Get-Counter -Counter $counterPath -SampleInterval 1 -MaxSamples 1 -ErrorAction Stop
    $gpuSamples += ($s.CounterSamples | Measure-Object -Property CookedValue -Sum).Sum
  } catch { Start-Sleep -Seconds 1; $gpuErr = $_.Exception.Message }
}
$p.Refresh()
$elapsed = ((Get-Date) - $t0).TotalSeconds
$cpuPct = 100 * ($p.TotalProcessorTime.TotalSeconds - $cpu0) / $elapsed / $cores
$gpuAvg = if ($gpuSamples.Count) { ($gpuSamples | Measure-Object -Average).Average } else { -1 }
$gpuMax = if ($gpuSamples.Count) { ($gpuSamples | Measure-Object -Maximum).Maximum } else { -1 }
"RESULT idle seconds={0:0} cpu%={1:0.00} gpu%avg={2:0.00} gpu%max={3:0.00} workingSetMB={4:0} privateMB={5:0} gpuSamples={6} {7}" -f $elapsed, $cpuPct, $gpuAvg, $gpuMax, ($p.WorkingSet64/1MB), ($p.PrivateMemorySize64/1MB), $gpuSamples.Count, $gpuErr
