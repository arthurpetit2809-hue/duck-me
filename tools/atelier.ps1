# Duck Me - Atelier de fabrication
# 1) Prepare l'ordinateur (SDK .NET, outil vpk) et teste si Windows laisse passer un .exe compile ici.
# 2) Attend ensuite des demandes de Claude (fichier .atelier\request.txt) et execute UNIQUEMENT
#    des actions fixes : build, run, stop, pack <version>, install. Aucune autre commande n'est executee.
# Fermer cette fenetre arrete l'atelier.

$ErrorActionPreference = 'Continue'
$ProgressPreference = 'SilentlyContinue'
$Root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$AtelierDir = Join-Path $Root '.atelier'
New-Item -ItemType Directory -Force -Path $AtelierDir | Out-Null
$SetupLog = Join-Path $AtelierDir 'setup-log.txt'
$Host.UI.RawUI.WindowTitle = 'Duck Me - Atelier (laisser ouvert)'

function Refresh-Path {
    $m = [Environment]::GetEnvironmentVariable('Path', 'Machine')
    $u = [Environment]::GetEnvironmentVariable('Path', 'User')
    $env:Path = "$m;$u;$env:USERPROFILE\.dotnet\tools"
}
function Has($c) { [bool](Get-Command $c -ErrorAction SilentlyContinue) }
function Log($msg) {
    $line = "[{0}] {1}" -f (Get-Date -Format 'HH:mm:ss'), $msg
    Write-Host $line
    Add-Content -Path $SetupLog -Value $line -Encoding UTF8
}

# ---------------------------------------------------------------- PREPARATION
Set-Content -Path $SetupLog -Value "=== Setup $(Get-Date -Format s) ===" -Encoding UTF8
Refresh-Path
Log ("Windows: " + [Environment]::OSVersion.VersionString)
try {
    $sac = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\CI\Policy' -ErrorAction Stop).VerifiedAndReputablePolicyState
    Log "SAC_STATE=$sac   (0=desactive, 1=actif, 2=evaluation)"
} catch { Log "SAC_STATE=inconnu" }

$needSdk = $true
if (Has dotnet) {
    $sdks = & dotnet --list-sdks 2>&1
    Log ("SDKs: " + ($sdks -join ' | '))
    foreach ($s in $sdks) { if ("$s" -match '^(\d+)\.' -and [int]$Matches[1] -ge 10) { $needSdk = $false } }
} else { Log "dotnet absent" }

if ($needSdk) {
    if (Has winget) {
        Log "Installation du SDK .NET 10 (une fenetre d'autorisation Windows peut s'ouvrir : accepte-la)..."
        winget install --id Microsoft.DotNet.SDK.10 -e --accept-source-agreements --accept-package-agreements 2>&1 | Out-String | ForEach-Object { Add-Content $SetupLog $_ }
        Refresh-Path
        if (Has dotnet) { Log ("SDKs: " + ((& dotnet --list-sdks) -join ' | ')) } else { Log "ECHEC: dotnet toujours absent" }
    } else { Log "ECHEC: winget absent" }
}

if (Has dotnet) {
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_NOLOGO = '1'
    if (-not (Has vpk)) {
        Log "Installation de l'outil vpk (Velopack, pour les mises a jour)..."
        & dotnet tool install -g vpk 2>&1 | Out-String | ForEach-Object { Add-Content $SetupLog $_ }
        Refresh-Path
    }
    if (Has vpk) { Log ("VPK=" + ((& dotnet tool list -g | Select-String 'vpk') -join ' ')) } else { Log "ECHEC: vpk absent" }

    # Test : un petit .exe compile ici est-il autorise par Windows ?
    $t = Join-Path $AtelierDir 'sactest'
    if (-not (Test-Path (Join-Path $t 'sactest.csproj'))) {
        & dotnet new console -o $t -n sactest --force 2>&1 | Out-Null
    }
    & dotnet build $t -c Release -o (Join-Path $t 'out') 2>&1 | Out-String | ForEach-Object { Add-Content $SetupLog $_ }
    $exe = Join-Path $t 'out\sactest.exe'
    try {
        $o = & $exe 2>&1
        Log "EXE_TEST=OK ($o)"
    } catch {
        Log "EXE_TEST=BLOQUE ($($_.Exception.Message))"
    }
}
Log "SETUP_DONE"

# ---------------------------------------------------------------- ATELIER
$Proj = Join-Path $Root 'src\DuckMe\DuckMe.csproj'
$BinExe = Join-Path $Root 'src\DuckMe\bin\Release\net10.0-windows10.0.19041.0\DuckMe.exe'
$Req = Join-Path $AtelierDir 'request.txt'

function Stop-DuckMe { Get-Process DuckMe -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep -Milliseconds 500 }

function Do-Action($verb, $arg, $out) {
    switch ($verb) {
        'build' {
            Stop-DuckMe
            & dotnet build $Proj -c Release 2>&1 | Out-File $out -Encoding UTF8
            return $LASTEXITCODE
        }
        'run' {
            Stop-DuckMe
            if (-not (Test-Path $BinExe)) { "exe introuvable" | Out-File $out; return 1 }
            Start-Process -FilePath $BinExe -WorkingDirectory (Split-Path $BinExe)
            Start-Sleep 3
            $p = Get-Process DuckMe -ErrorAction SilentlyContinue
            "running=$([bool]$p)" | Out-File $out -Encoding UTF8
            if ($p) { return 0 } else { return 1 }
        }
        'stop' { Stop-DuckMe; "stopped" | Out-File $out; return 0 }
        'pack' {
            if ($arg -notmatch '^\d+\.\d+\.\d+$') { "version invalide" | Out-File $out; return 1 }
            Stop-DuckMe
            $pub = Join-Path $Root 'publish'
            $rel = Join-Path $Root 'releases'
            if (Test-Path $pub) { Remove-Item $pub -Recurse -Force }
            & dotnet publish $Proj -c Release -r win-x64 --self-contained true -p:Version=$arg -o $pub 2>&1 | Out-File $out -Encoding UTF8
            if ($LASTEXITCODE -ne 0) { return $LASTEXITCODE }
            $icon = Join-Path $Root 'src\DuckMe\Assets\duckme.ico'
            & vpk pack -u DuckMe -v $arg -r win-x64 -p $pub -e DuckMe.exe -o $rel --packTitle 'Duck Me' --packAuthors 'VILDO' -i $icon 2>&1 | Out-File $out -Append -Encoding UTF8
            return $LASTEXITCODE
        }
        'install' {
            Stop-DuckMe
            $setup = Join-Path $Root 'releases\DuckMe-win-Setup.exe'
            if (-not (Test-Path $setup)) { "setup introuvable" | Out-File $out; return 1 }
            Start-Process -FilePath $setup -Wait
            "installed" | Out-File $out -Encoding UTF8
            return 0
        }
        default { "action inconnue: $verb" | Out-File $out; return 1 }
    }
}

Write-Host ""
Write-Host "Atelier pret. Laisse cette fenetre ouverte (tu peux la reduire)." -ForegroundColor Green
while ($true) {
    if (Test-Path $Req) {
        $line = (Get-Content $Req -Raw).Trim()
        Remove-Item $Req -Force
        $parts = $line -split '\s+'
        $id = $parts[0]; $verb = $parts[1]; $arg = if ($parts.Count -gt 2) { $parts[2] } else { '' }
        if ($id -notmatch '^[A-Za-z0-9_-]+$') { continue }
        $out = Join-Path $AtelierDir "out-$id.txt"
        Write-Host ("[{0}] {1} {2}" -f (Get-Date -Format 'HH:mm:ss'), $verb, $arg) -ForegroundColor Cyan
        $code = Do-Action $verb $arg $out
        Set-Content -Path (Join-Path $AtelierDir "done-$id.txt") -Value "exit=$code" -Encoding UTF8
        Write-Host ("   -> exit=$code") -ForegroundColor $(if ($code -eq 0) { 'Green' } else { 'Red' })
    }
    Start-Sleep -Milliseconds 700
}
