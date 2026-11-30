@echo off
rem Wrapper for Invoke-ContextMenuTest.ps1; passes all arguments through and returns its exit code (0/1/2/3).
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Invoke-ContextMenuTest.ps1" %*
exit /b %ERRORLEVEL%
