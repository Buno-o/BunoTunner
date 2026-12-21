@echo off
rem BunoTunner - quick tests (run after build.bat). Changes nothing on the PC.
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Could not find the .NET Framework 4.x compiler.
  pause & exit /b 1
)
if not exist BunoTunner.exe (
  echo BunoTunner.exe not found: run build.bat first.
  pause & exit /b 1
)
"%CSC%" /nologo /target:exe /out:tests\Testes.exe /r:System.Drawing.dll tests\Testes.cs
if errorlevel 1 (
  echo ERROR compiling the tests - copy the messages above and send them to me.
  pause & exit /b 1
)
tests\Testes.exe "%~dp0BunoTunner.exe"
set RC=%errorlevel%
echo.
if not "%RC%"=="0" (echo There were failures: copy the result above and send it to me.) else (echo All good.)
pause
