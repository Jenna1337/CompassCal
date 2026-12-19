
@REM This file builds the project and packs the files into zip archives 
@REM that are ready to be uploaded to GitHub releases.
@REM It also spits out the ISO 8601 timestamp that gets put in changelog.txt

@REM shared vars with BuildReleases
@set "projectpath=%~dp0"

@set "packedpath=PackedRelease"

@IF [%1]==[/nobuild] GOTO AFTERBUILD
@IF [%1]==[/timeonly] GOTO PRINTBUILDTIME

@echo Publishing project...

@call BuildReleases.cmd /zip "%packedpath%"

@cd /d %projectpath%

:AFTERBUILD
@echo Packing projects...

@IF NOT EXIST %packedpath% @mkdir %packedpath%

@echo Finished packing projects. zip files are in %cd%\%packedpath%

:PRINTBUILDTIME
@rem Get the filemtime
@set filePath=CompassCal\publish\win-x64\CompassCal-win-x64.exe
@for /f "delims=" %%G in ('powershell -command "(Get-Item '%projectpath%\%filePath%').LastWriteTimeUtc.ToString('yyyy-MM-ddTHH:mm:ssZ')"') do @set "utcTime=%%G"

@REM this timestamp is what goes in changelog.txt
@echo Build time: %utcTime%
@echo Build time: %utcTime%>%packedpath%\buildtime.txt
@echo Done.
@pause

