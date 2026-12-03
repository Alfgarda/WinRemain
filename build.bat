@echo off
cd /d "%~dp0"
dotnet publish winui\WinRemain.csproj -c Release -o dist
if errorlevel 1 exit /b 1
del /q dist\WinRemain.pdb 2>nul
echo Build finished: dist\WinRemain.exe
