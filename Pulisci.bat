@Echo Off
RD /Q /S Bin
RD /Q /S Bin10
RD /Q /S Obj
RD /Q /S Obj10
RD /Q /S .vs
Del /F /A /S *.suo
Del /F /A /S *.csproj.user
Del /F /A /S *.csproj.webinfo
Del /F /A *.cache
Del /F /A msbuild.log
