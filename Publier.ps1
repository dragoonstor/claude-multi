# Compile, signe et publie la version indiquee dans ClaudeMulti.cs (const int Version).
param([string]$Coffre = "$env:USERPROFILE\Claude Multi - cle secrete", [string]$Notes, [ValidateSet('', 'oui', 'non')][string]$Comptes = '', [switch]$Oui)
$ErrorActionPreference = 'Stop'
trap { Write-Host "`n$($_.Exception.Message)" -ForegroundColor Red; exit 1 }
Set-Location $PSScriptRoot
$ossl = "$env:ProgramFiles\Git\mingw64\bin\openssl.exe"; $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
# Saisie masquee par PowerShell. OpenSSL recoit le mot de passe par une variable effacee aussitot apres.
function Read-Secret([string]$texte) { $s = Read-Host $texte -AsSecureString; (New-Object Net.NetworkCredential('', $s)).Password }
# Ignore espaces et caracteres invisibles, et repose la question si la reponse n'est pas claire.
function Read-OuiNon([string]$texte) { while ($true) { $r = ((Read-Host "$texte (oui/non)") -replace '[^A-Za-z]', '').ToLower(); if ($r -in 'oui', 'o') { return $true }; if ($r -in 'non', 'n') { return $false }; Write-Host 'Réponds par oui ou par non.' } }
function Invoke-Git { & git @args; if ($LASTEXITCODE -ne 0) { throw "git $($args[0]) a échoué." } }
if (-not (Test-Path cle-publique.xml)) { throw "Lance d'abord Creer-cle.ps1." }
$source = [IO.File]::ReadAllText("$PSScriptRoot\ClaudeMulti.cs")
$version = [int][regex]::Match($source, 'const int Version = (\d+);').Groups[1].Value
if (Test-Path maj\maj.txt) {
  $avant = [int][regex]::Match([IO.File]::ReadAllText("$PSScriptRoot\maj\maj.txt"), '(?m)^version=(\d+)').Groups[1].Value
  $ici = git rev-parse -q --verify HEAD; $la = git rev-parse -q --verify refs/remotes/origin/main
  if ($version -eq $avant -and $ici -and $ici -ne $la) {
    Write-Host "La version $version est déjà signée, mais pas encore en ligne. Nouvel essai d'envoi..."
    Invoke-Git push -u origin main; Write-Host "`nVersion $version publiée."; exit 0
  }
  if ($version -le $avant) { throw "La version $avant est déjà préparée. Augmente 'const int Version' dans ClaudeMulti.cs." }
}
$fuite = Get-ChildItem -File | Where-Object Name -ne 'multi.ico' | Select-String -SimpleMatch -Pattern $env:USERNAME, 'PRIVATE KEY-----' | Where-Object { $_.Path -notlike '*Publier.ps1' }
if ($fuite) { throw "Information personnelle ou clé privée trouvée : $($fuite[0].Filename), ligne $($fuite[0].LineNumber)." }
if (-not $Notes) { $Notes = Read-Host "Qu'est-ce qui change dans la version $version ? (une ligne)" }
if (-not $Comptes) { $Comptes = if (Read-OuiNon "Les comptes doivent-ils être fermés et rangés pendant cette mise à jour ? Non en général") { 'oui' } else { 'non' } }
$Notes = ($Notes -replace '\s+', ' ').Trim()

New-Item -ItemType Directory -Force maj, sortie | Out-Null
$bin = "$PSScriptRoot\maj\ClaudeMulti-$version.bin"; $exe = "$PSScriptRoot\sortie\ClaudeMulti-$version.exe"
& $csc /nologo /target:winexe /r:System.Management.dll /resource:depot.txt,depot.txt /resource:cle-publique.xml,cle-publique.xml /win32icon:multi.ico "/out:$exe" ClaudeMulti.cs
if ($LASTEXITCODE -ne 0) { throw 'La compilation a échoué.' }
$corps = "format=ClaudeMulti-maj-1`nversion=$version`nsha256=$((Get-FileHash $exe -Algorithm SHA256).Hash.ToLower())`ntaille=$((Get-Item $exe).Length)`ncomptes=$Comptes`nnotes=$Notes`n"
$tmp = "$PSScriptRoot\sortie\corps.txt"; [IO.File]::WriteAllText($tmp, $corps)
$env:CLAUDE_MULTI_MDP = Read-Secret "`nMot de passe de ta clé, pour signer la version $version"
& $ossl dgst -sha256 -passin env:CLAUDE_MULTI_MDP -sign (Join-Path $Coffre 'cle-privee.pem') -out "$tmp.sig" $tmp
$env:CLAUDE_MULTI_MDP = $null
if ($LASTEXITCODE -ne 0) { throw 'Signature impossible (mot de passe incorrect ?). Rien n''est publié.' }
$maj = [Text.Encoding]::UTF8.GetBytes([Convert]::ToBase64String([IO.File]::ReadAllBytes("$tmp.sig")) + "`n" + $corps)
# Meme verification que chez l'utilisateur, avant de publier.
[void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe))
$lu = [Maj]::Verifier($maj, [IO.File]::ReadAllText("$PSScriptRoot\cle-publique.xml").Trim())
if ($lu.Version -ne $version) { throw 'Vérification finale ratée. Rien n''est publié.' }
Copy-Item $exe $bin -Force; [IO.File]::WriteAllBytes("$PSScriptRoot\maj\maj.txt", $maj); Remove-Item $tmp, "$tmp.sig"
Get-ChildItem maj\ClaudeMulti-*.bin | Where-Object FullName -ne $bin | Remove-Item

# ZIP pour une premiere installation a la main
$zip = "$PSScriptRoot\sortie\Claude Multi.zip"; $dz = "$PSScriptRoot\sortie\Claude Multi"
Remove-Item $dz -Recurse -Force -ErrorAction SilentlyContinue; New-Item -ItemType Directory $dz | Out-Null
Copy-Item ClaudeMulti.cs, Installer.cmd, multi.ico, depot.txt, cle-publique.xml $dz; Compress-Archive $dz $zip -Force

Invoke-Git add -A
Invoke-Git status --short
if (-not $Oui -and -not (Read-OuiNon "`nMettre la version $version en ligne sur $((Get-Content depot.txt).Trim()) ?")) { Remove-Item maj\maj.txt; throw 'Annulé, rien n''est en ligne.' }
Invoke-Git commit -q -m "Version $version : $Notes"
Invoke-Git push -u origin main
Write-Host "`nVersion $version publiée. Elle est visible dans Claude Multi d'ici 5 minutes environ."
Write-Host "ZIP pour une première installation : $zip"