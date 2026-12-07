@echo off
setlocal
if "%~3"=="" (
  echo Usage: run-hf100.cmd "APPLICATION_DIRECTORY" HOST PORT
  exit /b 2
)
set "app=%~f1"
set "sdk=%app%\RFIDReaderAPI.jar"
if not exist "%sdk%" set "sdk=%app%\lib\RFIDReaderAPI.jar"
if not exist "%sdk%" (
  echo Reader SDK missing from application directory.
  exit /b 2
)
pushd "%~dp0" || exit /b 1
"%app%\jre\bin\java.exe" -cp "live;verifier.jar;lib/*;%sdk%" Hf100LiveCheck "%~2" "%~3"
set "result=%errorlevel%"
popd
exit /b %result%
