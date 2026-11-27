@echo off
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "%~dp0tests\Run.ps1" %*
set "VCM_TEST_EXIT=%ERRORLEVEL%"
pause
exit /b %VCM_TEST_EXIT%
