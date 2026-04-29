@echo off
set PGPASSWORD=Q5H0Y8RkC4lrpHAoO6OooMEkUp3s0fwh
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "C:\Projects\sk_checkin\scripts\backup-restore-test.ps1" > "C:\Projects\sk_checkin\logs\restore-test-last.log" 2>&1
