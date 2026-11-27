@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0launcher\Build.ps1" -OutputPath "%~dp0work\vencord-manager-downloads\VencordManager.exe"
if errorlevel 1 (
    echo La preparation de la mise a jour a echoue.
) else (
    echo Dans GitHub Desktop, selectionne vencord-manager-downloads, valide le changement et clique sur Push origin.
)
pause
