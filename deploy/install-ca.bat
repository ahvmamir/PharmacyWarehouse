@echo off
rem Trust the PharmacyWarehouse local CA on THIS Windows PC (a staff PC, or the server itself).
rem Needs pharmacywarehouse-root.cer in the same folder. 1-install.bat puts both in the for-devices folder.
rem Only the public certificate is used here; never copy pharmacywarehouse-root.pfx to other PCs.
cd /d "%~dp0"
net session >nul 2>&1
if errorlevel 1 goto elevate
goto run

:elevate
echo Administrator rights are required. A new window will open and ask for permission.
powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
if errorlevel 1 goto elevfail
exit /b 0

:elevfail
echo Could not get administrator rights. Right-click this file and choose Run as administrator.
pause
exit /b 1

:run
title PharmacyWarehouse - trust certificate on this PC
if exist "%~dp0pharmacywarehouse-root.cer" goto havecert
echo pharmacywarehouse-root.cer was not found next to this file.
echo Copy the whole for-devices folder from the server desktop (Darubar-Certificates) and run this file from it.
pause
exit /b 1

:havecert
certutil -addstore -f Root "%~dp0pharmacywarehouse-root.cer"
if errorlevel 1 goto fail

echo.
echo The certificate is trusted on this PC. Close all browser windows and open the program again.
pause
exit /b 0

:fail
echo.
echo Installing the certificate failed. Read the message above.
pause
exit /b 1
