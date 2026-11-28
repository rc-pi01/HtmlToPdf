@Echo Off
Pushd "%~dp0"

SET PathDevEnv="C:\Program Files\Microsoft Visual Studio\18\Enterprise\Common7\IDE\devenv.exe"
IF NOT EXIST %PathDevEnv% SET PathDevEnv="C:\Program Files\Microsoft Visual Studio\18\Community\Common7\IDE\devenv.exe"
IF NOT EXIST %PathDevEnv% SET PathDevEnv="C:\Program Files\Microsoft Visual Studio\18\Professional\Common7\IDE\devenv.exe"

IF NOT EXIST %PathDevEnv% SET PathDevEnv="C:\Program Files\Microsoft Visual Studio\2022\Enterprise\Common7\IDE\devenv.exe"
IF NOT EXIST %PathDevEnv% SET PathDevEnv="C:\Program Files\Microsoft Visual Studio\2022\Community\Common7\IDE\devenv.exe"
IF NOT EXIST %PathDevEnv% SET PathDevEnv="C:\Program Files\Microsoft Visual Studio\2022\Professional\Common7\IDE\devenv.exe"

SET OutFile="%TEMP%\10001_Err.log"
IF EXIST %OutFile% Del /F /A %OutFile%
@Echo On
%PathDevEnv% "HtmlToPdf.sln" /rebuild Release /out %OutFile%
@Echo Off
IF EXIST %OutFile% Notepad %OutFile%
IF EXIST %OutFile% Del /F /A %OutFile%
