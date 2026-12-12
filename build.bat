@echo off
setlocal enabledelayedexpansion
set PAUSECMD=pause
if /i "%CI%"=="true" set PAUSECMD=rem
cd /d "%~dp0"
set PLAT=x64
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" (
  set PLAT=x86
  set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
)
if not exist "%CSC%" (
  echo Nao encontrei o compilador do .NET Framework 4.x. Instale o .NET Framework 4.8 e tente de novo.
  %PAUSECMD% & exit /b 1
)
if not exist libs\LibreHardwareMonitorLib.dll (
  echo Copie TODAS as .dll do LibreHardwareMonitor para a pasta libs\ e rode de novo. Veja LEIA-ME.txt
  %PAUSECMD% & exit /b 1
)
set ICON=
if exist BunoTunner.ico set ICON=/win32icon:BunoTunner.ico
set RES=
for %%f in (libs\*.dll) do set RES=!RES! /resource:%%f,%%~nxf
if exist libs\IntelMCHBAR.bin set RES=!RES! /resource:libs\IntelMCHBAR.bin,IntelMCHBAR.bin
rem imagens e dados (base64) do programa: src\Recursos\*.txt viram recursos "bt.<nome>" dentro do .exe
for %%f in (src\Recursos\*.txt) do set RES=!RES! /resource:%%f,bt.%%~nf
echo Compilando para %PLAT% ...
"%CSC%" /nologo /target:winexe /platform:%PLAT% /optimize+ /codepage:65001 /out:BunoTunner.exe /win32manifest:app.manifest !ICON! /lib:libs /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Management.dll /r:Microsoft.VisualBasic.dll /r:LibreHardwareMonitorLib.dll !RES! /recurse:src\*.cs
if errorlevel 1 (
  echo.
  echo ERRO de compilacao - copie as mensagens acima e me mande.
  %PAUSECMD% & exit /b 1
)
echo.
echo Pronto: BunoTunner.exe (portable, arquivo unico). Execute como Administrador.
%PAUSECMD%
