# Construit Driftless : interface (ui/) puis exe autonome dans dist/.
#   .\build.ps1          -> dist\Driftless.exe (un seul fichier, rien à installer)
#   .\build.ps1 -Run     -> construit puis lance la version de debug
param([switch]$Run)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

Write-Host '> Interface' -ForegroundColor Cyan
Push-Location "$root\ui"
if (-not (Test-Path node_modules)) { npm install }
npm run build
Pop-Location

if ($Run) {
    Write-Host '> Lancement (debug)' -ForegroundColor Cyan
    dotnet run --project "$root\src\Driftless\Driftless.csproj"
    return
}

Write-Host '> Exe autonome' -ForegroundColor Cyan
dotnet publish "$root\src\Driftless\Driftless.csproj" -c Release -o "$root\dist" --nologo
Get-Item "$root\dist\Driftless.exe" | ForEach-Object { '{0}  {1:N1} Mo' -f $_.FullName, ($_.Length / 1MB) }
