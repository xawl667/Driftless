# Construit Driftless : interface (ui/) puis exe autonome dans dist/.
#   .\build.ps1          -> dist\Driftless.exe (un seul fichier, rien à installer)
#   .\build.ps1 -Run     -> construit puis lance la version de debug
#   .\build.ps1          -> aussi dist\Driftless-Setup-x.y.z.exe si Inno Setup 6 est installé (-NoSetup pour s'en passer)
param([switch]$Run, [switch]$NoSetup)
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

# installateur (si Inno Setup est installé) : raccourcis, désinstallation, version lue dans le .csproj
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if ($NoSetup) { return }
if (-not $iscc) { Write-Host '  (Inno Setup absent : pas d''installateur)' -ForegroundColor DarkGray; return }
$version = ([xml](Get-Content "$root\src\Driftless\Driftless.csproj")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
Write-Host "> Installateur $version" -ForegroundColor Cyan
& $iscc /Q "/DAppVersion=$version" "$root\installer\Driftless.iss"
if ($LASTEXITCODE -ne 0) { throw "Inno Setup a échoué ($LASTEXITCODE)" }
Get-Item "$root\dist\Driftless-Setup-$version.exe" | ForEach-Object { '{0}  {1:N1} Mo' -f $_.FullName, ($_.Length / 1MB) }
