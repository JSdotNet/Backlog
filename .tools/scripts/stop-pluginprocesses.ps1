param(
  # The programs to close, by process name without .exe. -File passes several as one 'a,b'.
  [string[]]$Names = @('claude', 'copilot'),
  # Every program that runs from this folder is closed too: the MCP servers installed as .NET tools.
  [string]$ToolsFolder = (Join-Path $env:USERPROFILE '.dotnet\tools')
)

$ErrorActionPreference = 'Stop'

# Closes the programs that lock plugin files, before the steps that update plugins: Claude Desktop,
# Claude Code in every terminal, the Copilot CLI and the running MCP servers. They are ended without
# asking, so save your work in them first. This script and the programs that started it stay open.
# A setup step of the Dev PCs app: asks nothing, can run again without harm, and ends with
# exit 0 (done) or 1 (failed). Its row has no check, so it runs only when you tick it.

$Names = @($Names -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$toolsPrefix = [System.IO.Path]::GetFullPath($ToolsFolder).TrimEnd('\') + '\'

# This process and its parents: started from a Claude session, the script must not end itself.
$protected = @{}
$id = $PID
while ($id -gt 0 -and -not $protected.ContainsKey($id)) {
  $protected[$id] = $true
  $info = Get-CimInstance -ClassName Win32_Process -Filter "ProcessId = $id" -ErrorAction SilentlyContinue
  $id = if ($info) { [int]$info.ParentProcessId } else { 0 }
}

$found = @(Get-Process | Where-Object {
    -not $protected.ContainsKey($_.Id) -and
    ($Names -contains $_.Name -or ($_.Path -and $_.Path.StartsWith($toolsPrefix, [System.StringComparison]::OrdinalIgnoreCase)))
  })

if ($found.Count -eq 0) {
  Write-Host 'No program that locks plugin files is running.' -ForegroundColor Green
  exit 0
}

foreach ($process in $found) {
  Write-Host "Closing $($process.Name) (process $($process.Id))"
  Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
}

# One started as administrator refuses even the wait; it is open for as long as it is listed.
$open = @(foreach ($process in $found) {
    try { $ended = $process.WaitForExit(5000) } catch { $ended = -not (Get-Process -Id $process.Id -ErrorAction SilentlyContinue) }
    if (-not $ended) { $process }
  })
if ($open.Count -gt 0) {
  Write-Error "Still running: $(($open | ForEach-Object { "$($_.Name) (process $($_.Id))" }) -join ', '). Close them yourself, then run this step again."
  exit 1
}

# Windows releases a file slightly after the program that held it ended.
Start-Sleep -Milliseconds 500
Write-Host "Closed $($found.Count) program(s)." -ForegroundColor Green
exit 0
