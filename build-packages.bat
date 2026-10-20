@echo off
setlocal

set "REPOSITORY_ROOT=%~dp0"
set "SOLUTION=%REPOSITORY_ROOT%Aspose.Ocr.Foss.sln"
set "PROJECT=%REPOSITORY_ROOT%src\Aspose.Ocr.Foss.csproj"
set "OUTPUT_DIRECTORY=%REPOSITORY_ROOT%artifacts\packages"
set "PACKAGE_VERSION=26.10.0"

cd /d "%REPOSITORY_ROOT%"

where dotnet >nul 2>&1
if errorlevel 1 (
    echo [ERROR] The .NET SDK was not found. Install the .NET 10 SDK and try again.
    goto :failed
)

echo ============================================================
echo  Building Aspose.Ocr.FOSS for .NET %PACKAGE_VERSION%
echo ============================================================
echo.

echo [1/4] Restoring NuGet packages...
dotnet restore "%SOLUTION%"
if errorlevel 1 goto :failed

echo.
echo [2/4] Building all target frameworks in Release mode...
dotnet build "%SOLUTION%" --configuration Release --no-restore -p:Version=%PACKAGE_VERSION%
if errorlevel 1 goto :failed

echo.
echo [3/4] Running tests...
dotnet test "%SOLUTION%" --configuration Release --no-build --no-restore --logger "console;verbosity=minimal"
if errorlevel 1 goto :failed

echo.
echo [4/4] Creating the NuGet package...
if not exist "%OUTPUT_DIRECTORY%" mkdir "%OUTPUT_DIRECTORY%"
if exist "%OUTPUT_DIRECTORY%\Aspose.Ocr.FOSS.%PACKAGE_VERSION%.snupkg" del /q "%OUTPUT_DIRECTORY%\Aspose.Ocr.FOSS.%PACKAGE_VERSION%.snupkg"
dotnet pack "%PROJECT%" --configuration Release --no-build --no-restore --output "%OUTPUT_DIRECTORY%" -p:PackageVersion=%PACKAGE_VERSION%
if errorlevel 1 goto :failed

if not exist "%OUTPUT_DIRECTORY%\Aspose.Ocr.FOSS.%PACKAGE_VERSION%.nupkg" (
    echo [ERROR] The expected NuGet package was not created.
    goto :failed
)

echo.
echo ============================================================
echo  Build completed successfully.
echo  Packages: %OUTPUT_DIRECTORY%
echo ============================================================
echo.
dir /b "%OUTPUT_DIRECTORY%\Aspose.Ocr.FOSS.%PACKAGE_VERSION%.nupkg"
echo.

if /i not "%~1"=="--no-pause" pause
exit /b 0

:failed
echo.
echo ============================================================
echo  Build failed. Review the errors above.
echo ============================================================
echo.
if /i not "%~1"=="--no-pause" pause
exit /b 1
