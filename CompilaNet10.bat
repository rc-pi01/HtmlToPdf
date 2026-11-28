@Echo Off
Pushd "%~dp0"

Set OutFile="%TEMP%\10001_Err.log"
If Exist %OutFile% Del /F /A %OutFile%

@Echo On
dotnet build "%~dp0HtmlToPdf.Net10.slnx" --configuration Release > %OutFile%

@Echo Off
If Exist %OutFile% Notepad %OutFile%
If Exist %OutFile% Del /F /A %OutFile%
