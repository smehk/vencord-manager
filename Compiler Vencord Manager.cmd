@echo off
rem Teste puis recompile VencordManager.exe a la racine du dossier, puis le lance.
setlocal
set "ROOT=%~dp0"
set "PS=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
tasklist /FI "IMAGENAME eq VencordManager.exe" | find /I "VencordManager.exe" >nul
if not errorlevel 1 (
    echo Ferme Vencord Manager avant de compiler.
    pause
    exit /b 1
)
echo === Tests (une petite fenetre peut s'ouvrir pendant environ 30 secondes) ===
"%PS%" -NoProfile -ExecutionPolicy Bypass -File "%ROOT%tests\Run.ps1"
if errorlevel 1 (
    echo === ECHEC DES TESTS : VencordManager.exe n'a pas ete modifie ===
    pause
    exit /b 1
)
echo === Compilation de VencordManager.exe ===
"%PS%" -NoProfile -ExecutionPolicy Bypass -File "%ROOT%launcher\Build.ps1" -OutputPath "%ROOT%VencordManager.exe"
if errorlevel 1 (
    echo === ECHEC DE LA COMPILATION ===
    pause
    exit /b 1
)
echo === COMPILATION REUSSIE : lancement de Vencord Manager ===
start "" "%ROOT%VencordManager.exe"
timeout /t 5 >nul
exit /b 0
