@echo off
call linux\build.cmd
call windows\build.cmd
call android\build.cmd
call android\build.cmd aab
dotnet publish ../src/CapriceForever.Libretro -c Release -r win-x64 -o ../dist/