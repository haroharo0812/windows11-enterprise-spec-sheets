# Word の目次・フィールドを更新して保存する。build_docx.js で docx を作り直したあとに 1 回実行する。
#   powershell -ExecutionPolicy Bypass -File build\word_finalize.ps1
# 併せて確認用 PDF を出す場合は -Pdf を付ける（大きい文書の PDF 出力は Word が落ちやすいので既定では行わない）。
param(
  [string]$Dir = (Split-Path -Parent $PSScriptRoot),
  [switch]$Pdf,
  [string]$PdfDir = (Join-Path $PSScriptRoot 'pdf')
)

$ResKey = 'HKCU:\Software\Microsoft\Office\16.0\Word\Resiliency'

function Reset-WordState {
  # Word は一度クラッシュすると Resiliency キーが残り、以後すべての COM 自動化が
  # 0x800706BE（RPC 失敗）になる。プロセスを落としてキーを消すと復旧する。
  Get-Process WINWORD -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
  if (Test-Path $ResKey) { Remove-Item $ResKey -Recurse -Force -ErrorAction SilentlyContinue }
  Get-ChildItem $Dir -Filter '~$*' -Force -ErrorAction SilentlyContinue |
    Remove-Item -Force -ErrorAction SilentlyContinue
  Start-Sleep -Seconds 6
}

function Invoke-Finalize([string]$Path) {
  for ($try = 1; $try -le 3; $try++) {
    try {
      $w = New-Object -ComObject Word.Application
      $w.Visible = $false
      $w.DisplayAlerts = 0
      # 空文書を 1 つ開いて閉じる。これを挟まないと初回 Open が失敗することがある。
      $warm = $w.Documents.Add(); $warm.Close($false)

      $d = $w.Documents.Open($Path, $false, $false)
      foreach ($sr in $d.StoryRanges) { $null = $sr.Fields.Update() }
      for ($i = 1; $i -le $d.TablesOfContents.Count; $i++) { $d.TablesOfContents.Item($i).Update() }
      $d.Repaginate()
      $msg = 'OK pages={0} tables={1} (試行{2})' -f $d.ComputeStatistics(2), $d.Tables.Count, $try
      $d.Save()
      if ($Pdf) {
        New-Item -ItemType Directory -Force -Path $PdfDir | Out-Null
        $d.ExportAsFixedFormat((Join-Path $PdfDir ([IO.Path]::GetFileNameWithoutExtension($Path) + '.pdf')), 17, $false, 0)
      }
      $d.Close($false)
      $w.Quit()
      return $msg
    }
    catch {
      Reset-WordState
    }
  }
  return 'NG（3 回失敗）'
}

Reset-WordState
foreach ($f in Get-ChildItem $Dir -Filter *.docx | Where-Object { $_.Name -notlike '~$*' }) {
  '{0,-58} {1}' -f $f.Name, (Invoke-Finalize $f.FullName)
  Start-Sleep -Seconds 4
}
Get-ChildItem $Dir -Filter '~$*' -Force -ErrorAction SilentlyContinue |
  Remove-Item -Force -ErrorAction SilentlyContinue
