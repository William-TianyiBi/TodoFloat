@echo off
rem Build TodoFloat.exe with the C# compiler bundled in Windows (.NET Framework 4.x)
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
if not exist "%FW%\csc.exe" set FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319
"%FW%\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ /out:"%~dp0TodoFloat.exe" ^
 /r:"%FW%\WPF\PresentationFramework.dll" /r:"%FW%\WPF\PresentationCore.dll" /r:"%FW%\WPF\WindowsBase.dll" ^
 /r:System.Xaml.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
 "%~dp0TodoFloat.cs"
if errorlevel 1 (echo BUILD FAILED & pause & exit /b 1)
echo BUILD OK: %~dp0TodoFloat.exe
