# Cree la cle qui signe les mises a jour. A faire une seule fois.
param([string]$Coffre = "$env:USERPROFILE\Claude Multi - cle secrete")
$ErrorActionPreference = 'Stop'
trap { Write-Host "`n$($_.Exception.Message)" -ForegroundColor Red; exit 1 }
$ossl = "$env:ProgramFiles\Git\mingw64\bin\openssl.exe"
$cle = Join-Path $Coffre 'cle-privee.pem'
if (-not (Test-Path $ossl)) { throw "Git pour Windows est introuvable." }
if (Test-Path $cle) { throw "Une clé existe déjà : $cle. Je n'y touche pas, car la remplacer bloquerait les mises à jour déjà installées." }
New-Item -ItemType Directory -Force $Coffre | Out-Null
# Saisie masquee par PowerShell. OpenSSL recoit le mot de passe par une variable effacee aussitot apres.
function Read-Secret([string]$texte) { $s = Read-Host $texte -AsSecureString; (New-Object Net.NetworkCredential('', $s)).Password }
Write-Host "`nChoisis un mot de passe d'au moins 16 caractères, sans accent (4 mots au hasard, par exemple). Des étoiles s'affichent à la place.`n"
$mdp = Read-Secret 'Mot de passe'
if ($mdp.Length -lt 16 -or $mdp -match '[^\x20-\x7E]') { throw "Il faut au moins 16 caractères, sans accent. Recommence." }
if ($mdp -cne (Read-Secret 'Encore une fois')) { throw "Les deux mots de passe sont différents. Recommence." }
$env:CLAUDE_MULTI_MDP = $mdp
# La cle passe directement d'une commande a l'autre : elle n'est jamais ecrite sans mot de passe.
$env:Path = "$(Split-Path $ossl);$env:Path"
cmd /c "openssl genpkey -quiet -algorithm RSA -pkeyopt rsa_keygen_bits:3072 | openssl pkcs8 -topk8 -v2 aes-256-cbc -scrypt -passout env:CLAUDE_MULTI_MDP -out `"$cle`""
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $cle) -or (Get-Item $cle).Length -eq 0) { Remove-Item $cle -ErrorAction SilentlyContinue; throw "La clé n'a pas été créée. Recommence." }
$pub = Join-Path $Coffre 'cle-publique.pem'
& $ossl pkey -in $cle -passin env:CLAUDE_MULTI_MDP -pubout -out $pub
$env:CLAUDE_MULTI_MDP = $null; $mdp = $null
if ($LASTEXITCODE -ne 0) { Remove-Item $cle, $pub -ErrorAction SilentlyContinue; throw "La clé créée est illisible. Rien n'est gardé, recommence." }

function Read-Tlv([byte[]]$b, [int]$i) {
  [int]$l = $b[$i + 1]; $i += 2
  if ($l -band 128) { $n = $l -band 127; $l = 0; for ($k = 0; $k -lt $n; $k++) { $l = $l * 256 + $b[$i + $k] }; $i += $n }
  @{ Debut = $i; Fin = $i + $l }
}
$der = [Convert]::FromBase64String((((Get-Content $pub) -notmatch '-----') -join ''))
$spki = Read-Tlv $der 0; $algo = Read-Tlv $der $spki.Debut; $bits = Read-Tlv $der $algo.Fin; $seq = Read-Tlv $der ($bits.Debut + 1)
$n = Read-Tlv $der $seq.Debut; $e = Read-Tlv $der $n.Fin
$mod = $der[$n.Debut..($n.Fin - 1)]; if ($mod[0] -eq 0) { $mod = $mod[1..($mod.Length - 1)] }
$exp = $der[$e.Debut..($e.Fin - 1)]
[IO.File]::WriteAllText("$PSScriptRoot\cle-publique.xml", "<RSAKeyValue><Modulus>$([Convert]::ToBase64String([byte[]]$mod))</Modulus><Exponent>$([Convert]::ToBase64String([byte[]]$exp))</Exponent></RSAKeyValue>`n")
Write-Host "`nC'est fait. Ta clé privée est ici : $cle"
Write-Host "Garde une copie de ce fichier dans un endroit privé (clé USB, NAS perso). Ne la mets jamais en ligne."