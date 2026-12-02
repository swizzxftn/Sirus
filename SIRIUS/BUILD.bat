@echo off
setlocal
title SIRIUS - Publication Windows x64

rem Lance le script PowerShell officiel de publication.
rem Usage : BUILD.bat [-NoTests] [-NoPause]

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0BUILD.ps1" %*
set "EXITCODE=%ERRORLEVEL%"

if not "%EXITCODE%"=="0" (
    echo.
    echo La publication a echoue avec le code %EXITCODE%.
)

exit /b %EXITCODE%
