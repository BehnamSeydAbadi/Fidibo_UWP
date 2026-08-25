@echo off
setlocal
set "DEPLOY=C:\Program Files (x86)\Windows Kits\10\bin\10.0.15063.0\x86\WinAppDeployCmd.exe"
set "HERE=%~dp0"

if not exist "%DEPLOY%" (
  echo WinAppDeployCmd not found: %DEPLOY%
  exit /b 1
)

echo Installing Microsoft.VCLibs.ARM.Debug.14.00.appx ...
"%DEPLOY%" install -file "%HERE%Microsoft.VCLibs.ARM.Debug.14.00.appx" -ip 127.0.0.1
if errorlevel 1 (
  echo Failed. Unlock the phone, enable Developer Mode, and try Run as administrator.
  exit /b %errorlevel%
)

echo Installing Microsoft.VCLibs.ARM.14.00.appx ...
"%DEPLOY%" install -file "%HERE%Microsoft.VCLibs.ARM.14.00.appx" -ip 127.0.0.1
if errorlevel 1 exit /b %errorlevel%

echo Done. In VS2017 use Platform=ARM, Target=Device, then Rebuild + Deploy.
endlocal
