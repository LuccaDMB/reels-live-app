@echo off
title Reels Live App (Host)
cd /d "%~dp0"
echo Iniciando servidor Reels Live em http://localhost:5150 ...
echo Painel do Host: http://localhost:5150/host
echo Overlay da Live: http://localhost:5150/overlay
echo Espectadores:    http://localhost:5150/
echo.
start "" "http://localhost:5150/host"
dotnet run --no-launch-profile
pause
