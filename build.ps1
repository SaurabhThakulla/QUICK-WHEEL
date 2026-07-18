$ErrorActionPreference = "Stop"

function Invoke-DotNet {
    param([Parameter(ValueFromRemainingArguments = $true)][string[]]$Arguments)

    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments -join ' ') failed with exit code $LASTEXITCODE."
    }
}

$projectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $projectRoot

Write-Host "Restoring QuickWheel..." -ForegroundColor Cyan
Invoke-DotNet restore ".\QuickWheel.sln"

Write-Host "Building QuickWheel..." -ForegroundColor Cyan
Invoke-DotNet build ".\QuickWheel.sln" "-c" "Release" "--no-restore"

Write-Host "Publishing a self-contained Windows x64 build..." -ForegroundColor Cyan
Remove-Item ".\publish" -Recurse -Force -ErrorAction SilentlyContinue
Invoke-DotNet publish ".\src\QuickWheel\QuickWheel.csproj" `
    "-c" "Release" `
    "-r" "win-x64" `
    "--self-contained" "true" `
    "-o" ".\publish"

Write-Host "" 
Write-Host "QuickWheel published successfully." -ForegroundColor Green
Write-Host "Open: $projectRoot\publish\QuickWheel.exe" -ForegroundColor Green
