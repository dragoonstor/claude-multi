# Change le mot de passe de la cle privee. La cle reste la meme : rien n'est a republier.
param([string]$Coffre = "$env:USERPROFILE\Claude Multi - cle secrete")
$ErrorActionPreference = 'Stop'
trap { $env:CLAUDE_MULTI_MDP = $null; $env:CLAUDE_MULTI_NEUF = $null; Write-Host "`n$($_.Exception.Message)" -ForegroundColor Red; exit 1 }
$ossl = "$env:ProgramFiles\Git\mingw64\bin\openssl.exe"
$cle = Join-Path $Coffre 'cle-privee.pem'; $neuve = "$cle.neuve"
if (-not (Test-Path $cle)) { throw "Clé introuvable : $cle" }
function Read-Secret([string]$texte) { $s = Read-Host $texte -AsSecureString; (New-Object Net.NetworkCredential('', $s)).Password }
Write-Host "`nDes étoiles s'affichent pendant que tu tapes.`n"
$env:CLAUDE_MULTI_MDP = Read-Secret 'Mot de passe ACTUEL'
$avant = & $ossl pkey -in $cle -passin env:CLAUDE_MULTI_MDP -pubout
if ($LASTEXITCODE -ne 0) { throw "Le mot de passe actuel n'est pas le bon. Rien n'est changé." }
$mdp = Read-Secret 'NOUVEAU mot de passe (16 caractères minimum, sans accent)'
if ($mdp.Length -lt 16 -or $mdp -match '[^\x20-\x7E]') { throw "Il faut au moins 16 caractères, sans accent. Rien n'est changé." }
if ($mdp -ceq $env:CLAUDE_MULTI_MDP) { throw "C'est le même mot de passe. Rien n'est changé." }
if ($mdp -cne (Read-Secret 'Encore une fois')) { throw "Les deux mots de passe sont différents. Rien n'est changé." }
$env:CLAUDE_MULTI_NEUF = $mdp
& $ossl pkcs8 -topk8 -v2 aes-256-cbc -scrypt -in $cle -passin env:CLAUDE_MULTI_MDP -out $neuve -passout env:CLAUDE_MULTI_NEUF
$code = $LASTEXITCODE; $apres = if ($code -eq 0) { & $ossl pkey -in $neuve -passin env:CLAUDE_MULTI_NEUF -pubout }
$env:CLAUDE_MULTI_MDP = $null; $env:CLAUDE_MULTI_NEUF = $null; $mdp = $null
if ($code -ne 0 -or -not $apres -or ("$apres" -ne "$avant")) { Remove-Item $neuve -ErrorAction SilentlyContinue; throw "Le changement a échoué. L'ancienne clé est conservée." }
Move-Item $neuve $cle -Force
Write-Host "`nMot de passe changé. Remplace aussi toutes les copies de cle-privee.pem : les anciennes s'ouvrent encore avec l'ancien mot de passe."