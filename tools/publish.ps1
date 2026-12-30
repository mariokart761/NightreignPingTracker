# 建置兩種單一執行檔：
#   artifacts\publish\portable\NightreignPingTracker.exe        需安裝 .NET 10 Desktop Runtime
#   artifacts\publish\self-contained\NightreignPingTracker.exe  內含 runtime，免安裝
# 用法：powershell -ExecutionPolicy Bypass -File tools\publish.ps1
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$project = Join-Path $root 'src\NPT.App\NPT.App.csproj'

foreach ($profile in 'Portable', 'SelfContained') {
    Write-Host "== $profile ==" -ForegroundColor Cyan
    # ContinuousIntegrationBuild：內嵌的除錯符號不寫入本機路徑（含使用者名稱）。
    dotnet publish $project -p:PublishProfile=$profile -p:ContinuousIntegrationBuild=true -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "publish $profile failed" }
}

Get-ChildItem (Join-Path $root 'artifacts\publish') -Recurse -File |
    Select-Object @{ n = 'File'; e = { $_.FullName.Substring($root.Path.Length + 1) } },
                  @{ n = 'MB'; e = { [Math]::Round($_.Length / 1MB, 1) } } |
    Format-Table -AutoSize
