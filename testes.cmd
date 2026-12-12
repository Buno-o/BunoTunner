@echo off
rem BunoTunner - testes rapidos (rode depois do build.bat). Nao altera nada no PC.
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Nao encontrei o compilador do .NET Framework 4.x.
  pause & exit /b 1
)
if not exist BunoTunner.exe (
  echo BunoTunner.exe nao encontrado: rode o build.bat primeiro.
  pause & exit /b 1
)
"%CSC%" /nologo /target:exe /out:tests\Testes.exe /r:System.Drawing.dll tests\Testes.cs
if errorlevel 1 (
  echo ERRO ao compilar os testes - copie as mensagens acima e me mande.
  pause & exit /b 1
)
tests\Testes.exe "%~dp0BunoTunner.exe"
set RC=%errorlevel%
echo.
if not "%RC%"=="0" (echo Houve falhas: copie o resultado acima e me mande.) else (echo Tudo certo.)
pause
