@echo off
rem Builds Cudadak.exe with the C# compiler that ships with Windows (.NET Framework 4)
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
"%CSC%" /nologo /target:winexe /optimize /codepage:65001 /win32icon:src\icon.ico /resource:src\chara.png,chara.png /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:Cudadak.exe src\Cudadak.cs
if errorlevel 1 (echo 빌드 실패 & pause & exit /b 1)
echo Cudadak.exe 완성!
pause
