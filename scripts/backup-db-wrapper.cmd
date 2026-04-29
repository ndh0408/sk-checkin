@echo off
set PGPASSWORD=Q5H0Y8RkC4lrpHAoO6OooMEkUp3s0fwh
REM Telegram alert vars — same as NSSM service config. Backup script sends alerts on failure.
set TELEGRAM_BOT_TOKEN=8770247229:AAGYRvG0dwVutLvUpvzwLzpU9FJRdNqD7hA
set TELEGRAM_CHAT_ID=6862779638
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "C:\Projects\sk_checkin\scripts\backup-db.ps1"
