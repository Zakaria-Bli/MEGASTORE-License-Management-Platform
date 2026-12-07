@echo off
setlocal
if "%~1"=="" (
  echo Supply the full path to the application java.exe.
  exit /b 2
)
set "JAVA_EXE=%~f1"
pushd "%~dp0" || exit /b 1
"%JAVA_EXE%" -version || exit /b 1
"%JAVA_EXE%" -cp "verifier.jar;lib/*;vectors" com.megastore.licensing.BenchVectors %2
set "result=%errorlevel%"
popd
exit /b %result%
