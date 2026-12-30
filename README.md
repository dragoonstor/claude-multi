# Claude Multi

Plusieurs comptes Claude Desktop sur un même PC Windows, chacun avec son raccourci, sa couleur et sa place dans la barre des tâches.

Projet personnel, **sans lien avec Anthropic**. Le dessin des icônes est lu dans l'app Claude déjà installée sur le PC : il n'est pas fourni ici.

## Installer

1. Installe Claude depuis https://claude.ai/download.
2. Sur cette page : **Code**, puis **Download ZIP**. Clic droit sur le ZIP, **Extraire tout**.
3. Double-clique sur `Installer.cmd`. Le programme est compilé sur ton PC avec l'outil fourni par Windows.

## Mises à jour

Claude Multi cherche une nouvelle version quand on l'ouvre, et n'installe rien sans un clic. Chaque version est signée (RSA 3072, SHA-256) avec une clé qui n'est pas sur GitHub. Une version modifiée, signée par une autre clé ou plus ancienne est refusée.

## Publier une version

Augmente `const int Version` dans `ClaudeMulti.cs`, puis lance `Publier.ps1`.