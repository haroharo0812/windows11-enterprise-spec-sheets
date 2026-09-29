<#
.SYNOPSIS
    MS Learn の定期取得を Windows のタスク スケジューラに登録・解除・確認する。

.DESCRIPTION
    SpecViewer.exe --check を指定した間隔で実行する。画面は出ず、結果は
    %LOCALAPPDATA%\SpecViewer\updates の sources.json / history.json / check-log.txt に残る。
    更新が見つかった場合は、次にビューアーを起動したときに status bar と目次で知らせる。

    管理者権限は不要（サインインしているユーザーのタスクとして登録する）。

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File schedule-check.ps1 -Register
    powershell -ExecutionPolicy Bypass -File schedule-check.ps1 -Register -Weekday Monday -At 09:00
    powershell -ExecutionPolicy Bypass -File schedule-check.ps1 -Register -Daily -At 12:30
    powershell -ExecutionPolicy Bypass -File schedule-check.ps1 -Status
    powershell -ExecutionPolicy Bypass -File schedule-check.ps1 -RunNow
    powershell -ExecutionPolicy Bypass -File schedule-check.ps1 -Unregister
#>
[CmdletBinding(DefaultParameterSetName = 'Status')]
param(
    [Parameter(ParameterSetName = 'Register')][switch]$Register,
    [Parameter(ParameterSetName = 'Register')][switch]$Daily,
    [Parameter(ParameterSetName = 'Register')][ValidateSet('Monday','Tuesday','Wednesday','Thursday','Friday','Saturday','Sunday')]
    [string]$Weekday = 'Monday',
    [Parameter(ParameterSetName = 'Register')][string]$At = '09:00',
    [Parameter(ParameterSetName = 'Unregister')][switch]$Unregister,
    [Parameter(ParameterSetName = 'Status')][switch]$Status,
    [Parameter(ParameterSetName = 'RunNow')][switch]$RunNow
)

$ErrorActionPreference = 'Stop'
$TaskName = 'SpecViewer 最新情報の取得'
$Exe = Join-Path $PSScriptRoot 'app\SpecViewer.exe'
$LogDir = Join-Path $env:LOCALAPPDATA 'SpecViewer\updates'

function Show-Status {
    $task = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
    if (-not $task) {
        Write-Output "登録なし。-Register で登録できます。"
        return
    }
    $info = Get-ScheduledTaskInfo -TaskName $TaskName
    Write-Output "タスク名     : $TaskName"
    Write-Output "状態         : $($task.State)"
    Write-Output "実行内容     : $($task.Actions[0].Execute) $($task.Actions[0].Arguments)"
    $names = @('日曜','月曜','火曜','水曜','木曜','金曜','土曜')
    foreach ($t in $task.Triggers) {
        $when = '毎日'
        if ($t.DaysOfWeek) {
            # DaysOfWeek はビット フラグ（1=日曜, 2=月曜, 4=火曜 …）
            $days = @()
            for ($i = 0; $i -lt 7; $i++) { if ($t.DaysOfWeek -band (1 -shl $i)) { $days += $names[$i] } }
            $when = '毎週 ' + ($days -join '・')
        }
        Write-Output "スケジュール : $when $([datetime]$t.StartBoundary | Get-Date -Format 'HH:mm')"
    }
    Write-Output "前回の実行   : $($info.LastRunTime)（結果 $($info.LastTaskResult)）"
    Write-Output "次回の実行   : $($info.NextRunTime)"
    $log = Join-Path $LogDir 'check-log.txt'
    if (Test-Path $log) {
        Write-Output ""
        Write-Output "直近の取得記録（$log）"
        Get-Content $log -Tail 5 | ForEach-Object { "  $_" }
    }
}

switch ($PSCmdlet.ParameterSetName) {
    'Register' {
        if (-not (Test-Path $Exe)) {
            throw "SpecViewer.exe が見つかりません: $Exe`n先に dotnet publish -c Release -o app を実行してください。"
        }

        $action = New-ScheduledTaskAction -Execute $Exe -Argument '--check' -WorkingDirectory (Split-Path $Exe)
        $trigger = if ($Daily) {
            New-ScheduledTaskTrigger -Daily -At $At
        } else {
            New-ScheduledTaskTrigger -Weekly -DaysOfWeek $Weekday -At $At
        }
        # 電源・ネットワークの条件。ノート PC でも動くようにバッテリー時の停止は外す
        $settings = New-ScheduledTaskSettingsSet `
            -StartWhenAvailable `
            -DontStopIfGoingOnBatteries `
            -AllowStartIfOnBatteries `
            -RunOnlyIfNetworkAvailable `
            -ExecutionTimeLimit (New-TimeSpan -Minutes 30) `
            -MultipleInstances IgnoreNew
        $principal = New-ScheduledTaskPrincipal -UserId "$env:USERDOMAIN\$env:USERNAME" -LogonType Interactive -RunLevel Limited

        Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger `
            -Settings $settings -Principal $principal -Force `
            -Description 'MS Learn から出典の最新版を取得し、記録した更新日・前回の本文と突き合わせる（SpecViewer）。' | Out-Null

        Write-Output "登録しました。"
        Show-Status
    }
    'Unregister' {
        Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
        Write-Output "解除しました。"
    }
    'RunNow' {
        Start-ScheduledTask -TaskName $TaskName
        Write-Output "実行を開始しました。完了まで 30 秒ほどかかります。"
    }
    default { Show-Status }
}
