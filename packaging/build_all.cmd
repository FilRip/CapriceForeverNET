@echo off
call linux\build.cmd
call windows\build.cmd
call android\build.cmd
call android\build.cmd aab
