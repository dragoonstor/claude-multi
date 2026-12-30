@echo off
title Installation de Claude Multi
set "DEST=%USERPROFILE%\Claude Multi"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%~dp0ClaudeMulti.cs" (
  echo Fais d'abord clic droit sur le ZIP puis "Extraire tout", et relance ce fichier.
  goto fin
)
if not exist "%LOCALAPPDATA%\Microsoft\WindowsApps\claude-desktop.exe" (
  echo Claude n'est pas installe ou pas a jour. Installe-le depuis https://claude.ai/download puis relance ce fichier.
  goto fin
)
if not exist "%CSC%" (
  echo Composant .NET Framework introuvable : %CSC%
  goto fin
)
if not exist "%DEST%" mkdir "%DEST%"
"%CSC%" /nologo /target:winexe /r:System.Management.dll "/resource:%~dp0depot.txt,depot.txt" "/resource:%~dp0cle-publique.xml,cle-publique.xml" "/win32icon:%~dp0multi.ico" "/out:%DEST%\nouveau.exe" "%~dp0ClaudeMulti.cs" || goto erreur
del /q "%DEST%\*.ancien" >nul 2>&1
if exist "%DEST%\Claude Multi.exe" ren "%DEST%\Claude Multi.exe" "%RANDOM%%RANDOM%.ancien" || goto erreur
ren "%DEST%\nouveau.exe" "Claude Multi.exe" || goto erreur
start "" /wait "%DEST%\Claude Multi.exe" --install
if errorlevel 1 goto erreur
echo Rangement de tes comptes : ils se ferment et se rouvrent tout seuls...
set "RATE="
start "" /wait "%DEST%\Claude Multi.exe" --deplacer
if errorlevel 1 set "RATE=1"
echo.
type "%DEST%\bilan.txt"
start "" "%DEST%\Claude Multi.exe" --watch-all
if defined RATE (
  echo.
  echo Un compte n'a pas pu etre range. Redemarre le PC, puis relance ce fichier.
  goto fin
)
echo.
echo C'est installe. Tes comptes et tes reglages sont conserves.
echo Apres une mise a jour de Claude, tes autres comptes se rouvriront tout seuls.
echo Pour ajouter ou gerer des comptes, ouvre "Claude Multi" sur le Bureau.
goto fin
:erreur
echo.
echo L'installation a echoue. Garde le message ci-dessus pour comprendre pourquoi.
:fin
echo.
pause