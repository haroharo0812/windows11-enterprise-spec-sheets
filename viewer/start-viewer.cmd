@echo off
setlocal
cd /d "%~dp0"

set EXE=src\SpecViewer.App\bin\Debug\net10.0-windows\SpecViewer.exe

if not exist "%EXE%" (
    echo ビルドしています（初回のみ 1 分程度かかります）...
    dotnet build src\SpecViewer.App\SpecViewer.App.csproj -v q --nologo
    if errorlevel 1 (
        echo ビルドに失敗しました。.NET 10 SDK が入っているか確認してください。
        pause
        exit /b 1
    )
)

start "" "%EXE%"
endlocal
