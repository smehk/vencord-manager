@echo off
setlocal
set "ROOT=%~dp0"
set "PUBLISH=%ROOT%work\vencord-manager-downloads"
powershell -NoProfile -ExecutionPolicy Bypass -File "%ROOT%launcher\Build.ps1" -OutputPath "%PUBLISH%\VencordManager.exe"
if errorlevel 1 goto failed
rem L'installateur est compile par GitHub a partir de ces deux fichiers.
node -e "const fs=require('node:fs'),p=require('node:path');const [root,out]=process.argv.slice(1);const dir=p.join(out,'installer');fs.mkdirSync(dir,{recursive:true});fs.copyFileSync(p.join(root,'installer','VencordManager.iss'),p.join(dir,'VencordManager.iss'));fs.copyFileSync(p.join(root,'launcher','Launcher.ico'),p.join(dir,'VencordManager.ico'))" "%ROOT:~0,-1%" "%PUBLISH%"
if errorlevel 1 goto failed
echo Dans GitHub Desktop, selectionne vencord-manager-downloads, valide les changements et clique sur Push origin.
echo GitHub publiera VencordManager.exe et VencordManagerSetup.exe automatiquement.
pause
exit /b 0
:failed
echo La preparation de la mise a jour a echoue.
pause
exit /b 1
