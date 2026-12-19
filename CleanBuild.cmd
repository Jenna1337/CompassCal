
@REM cleans up all the junk Visual Studio generates when building the projects

RMDIR /S /Q "%~dp0PackedRelease\"

RMDIR /S /Q "%~dp0CompassCal\bin\"
RMDIR /S /Q "%~dp0CompassCal\obj\"
RMDIR /S /Q "%~dp0CompassCal\publish\"

