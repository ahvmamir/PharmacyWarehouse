@echo off
rem Restore a database backup file over the live database. The current database is kept in the pre-restore folder.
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
title PharmacyWarehouse - restore backup
echo ============================================
echo Restore a database backup
echo ============================================
echo Everything entered after the time of the backup will be LOST.
echo The current database is not deleted: it is moved to the pre-restore folder inside the data folder.
echo The program is stopped for a short time. Users must log in again after the restore.
echo.

set "BACKUP="
echo Default backup folder: %PUBLIC%\Documents\Darubar-Backups
echo Backup files are named like pharmacywarehouse-20261120-023000.db (date and UTC time).
:askfile
set /p "BACKUP=Full path of the backup file (or drag the file into this window): "
if not defined BACKUP goto askfile

set "BACKUP=%BACKUP:"=%"
if not exist "%BACKUP%" (
  echo File not found: %BACKUP%
  set "BACKUP="
  goto askfile
)
echo Backup file: %BACKUP%
set "CONFIRM="
set /p "CONFIRM=Type YES in capital letters to restore, anything else cancels: "
if not "%CONFIRM%"=="YES" goto cancel

powershell -NoProfile -Command "Unblock-File -Path '%~dp0restore-backup.ps1'"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0restore-backup.ps1" -BackupFile "%BACKUP%"
if errorlevel 1 goto fail

echo.
echo Restore finished. Run health-check.bat, then log in and check the data.
pause
exit /b 0

:cancel
echo.
echo Cancelled. Nothing was changed.
pause
exit /b 0

:fail
echo.
echo The restore stopped with an error. Read the message above.
echo If the error came after the database was moved, the script has put the previous database back.
pause
exit /b 1
