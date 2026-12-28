param(
    [int]$IntervalMinutes = 10,
    [switch]$Remove
)

$ErrorActionPreference = 'Stop'
$TaskName = 'TiaVciWatch'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
# Must use pythonw.exe: python.exe is a console binary and flashes a black window on every scheduled run.
$py = (Get-Command pythonw -ErrorAction SilentlyContinue).Source
if (-not $py) { $py = (Get-Command python).Source -replace 'python\.exe$','pythonw.exe' }
if (-not (Test-Path $py)) { throw "pythonw.exe not found ($py)" }
$script = Join-Path $here 'watch.py'

if ($Remove) {
    Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
    "Removed scheduled task $TaskName"
    return
}

if (-not (Test-Path $script)) { throw "Not found: $script" }

# Run only while the current user is logged on: attaching to the engineer's open TIA Portal GUI requires their session.
# Note: -RepetitionInterval requires -RepetitionDuration in Windows PowerShell 5.1 (otherwise ParameterArgumentValidationError).
# Use 10 years (3650 days) as effectively indefinite.
$action  = New-ScheduledTaskAction -Execute $py -Argument ('"{0}"' -f $script) -WorkingDirectory $here
$trigger = New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(1) `
           -RepetitionInterval (New-TimeSpan -Minutes $IntervalMinutes) `
           -RepetitionDuration (New-TimeSpan -Days 3650)
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
            -StartWhenAvailable -ExecutionTimeLimit (New-TimeSpan -Minutes 15) `
            -MultipleInstances IgnoreNew -Priority 7

Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Settings $settings `
    -Description "Auto-export TIA Portal program changes and commit to git (read-only attach; never opens or writes to projects)" -Force | Out-Null

"Registered scheduled task $TaskName (every $IntervalMinutes minutes)."
"Inspect:   Get-ScheduledTask $TaskName | Get-ScheduledTaskInfo"
"Pause:     Disable-ScheduledTask $TaskName    Resume: Enable-ScheduledTask $TaskName"
"Uninstall: .\register-task.ps1 -Remove"
