@echo off
rem Open the local BrainHarbor traffic dashboard (WI-587) at http://localhost:5086.
rem Double-click this file (or its desktop shortcut). Close this window to stop the dashboard.
title BrainHarbor traffic dashboard
set "ROOT=%~dp0..\.."

call az account get-access-token --tenant d093e636-36b2-4ef1-81f2-bbea026bf10b --query expiresOn -o tsv >nul 2>&1
if errorlevel 1 (
    echo Your Azure login is missing or expired. Opening the sign-in now...
    call az login --tenant d093e636-36b2-4ef1-81f2-bbea026bf10b >nul
    if errorlevel 1 (
        echo Sign-in failed. Press any key to close.
        pause >nul
        exit /b 1
    )
)

echo Starting the dashboard. Your browser will open in a few seconds.
echo Close this window when you are done.
dotnet run --project "%ROOT%\tools\BrainHarbor.Traffic" --launch-profile http
if errorlevel 1 pause
