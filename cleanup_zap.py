"""Clean up ZAP scan junk data from PostgreSQL database"""
import subprocess
import sys

DB_CONN = "Host=localhost;Port=5432;Database=sk_checkin;Username=postgres;Password=DucHuy9617@"

# Build psql commands to delete ZAP data
cleanup_sql = """
-- Show what will be deleted
SELECT 'Users to delete:' AS info, COUNT(*) AS count FROM "Users" WHERE "FullName" = 'ZAP' OR "Username" = 'ZAP' OR "Email" LIKE '%owasp%' OR "Email" LIKE '%() {%' OR "Email" LIKE '%/bin/%' OR "Email" LIKE '%/etc/%' OR "Email" LIKE '%system.ini%' OR "Email" LIKE '%zaproxy%' OR "FullName" LIKE '%() {%' OR "FullName" LIKE '%/bin/%' OR "FullName" LIKE '%/etc/%' OR "FullName" LIKE '%system.ini%';

SELECT 'Events to delete:' AS info, COUNT(*) AS count FROM "Events" WHERE "EventName" = 'ZAP' OR "Venue" = 'ZAP' OR "EventName" LIKE '%owasp%';

-- Delete checkins for ZAP guests first (foreign key)
DELETE FROM "Checkins" WHERE "GuestId" IN (
    SELECT "Id" FROM "Guests" WHERE "EventId" IN (
        SELECT "Id" FROM "Events" WHERE "EventName" = 'ZAP' OR "Venue" = 'ZAP' OR "EventName" LIKE '%owasp%'
    )
);

-- Delete guests for ZAP events
DELETE FROM "Guests" WHERE "EventId" IN (
    SELECT "Id" FROM "Events" WHERE "EventName" = 'ZAP' OR "Venue" = 'ZAP' OR "EventName" LIKE '%owasp%'
);

-- Delete EventUsers for ZAP events
DELETE FROM "EventUsers" WHERE "EventId" IN (
    SELECT "Id" FROM "Events" WHERE "EventName" = 'ZAP' OR "Venue" = 'ZAP' OR "EventName" LIKE '%owasp%'
);

-- Delete ZAP events
DELETE FROM "Events" WHERE "EventName" = 'ZAP' OR "Venue" = 'ZAP' OR "EventName" LIKE '%owasp%';

-- Delete ZAP users
DELETE FROM "Users" WHERE "FullName" = 'ZAP' OR "Username" = 'ZAP' OR "Email" LIKE '%owasp%' OR "Email" LIKE '%() {%' OR "Email" LIKE '%/bin/%' OR "Email" LIKE '%/etc/%' OR "Email" LIKE '%system.ini%' OR "Email" LIKE '%zaproxy%' OR "FullName" LIKE '%() {%' OR "FullName" LIKE '%/bin/%' OR "FullName" LIKE '%/etc/%' OR "FullName" LIKE '%system.ini%' OR "Email" LIKE '%c:/%' OR "Email" LIKE '%c:\\\\%' OR "FullName" LIKE '%URL=%' OR "FullName" LIKE '%example.com%' OR "Email" = '/' OR "Email" = 'c:/';

-- Delete ZAP audit logs
DELETE FROM "AuditLogs" WHERE "UserName" = 'ZAP' OR "UserName" LIKE '%owasp%';

-- Verify
SELECT 'Remaining ZAP users:' AS info, COUNT(*) AS count FROM "Users" WHERE "FullName" = 'ZAP' OR "Email" LIKE '%owasp%' OR "Email" LIKE '%() {%';
SELECT 'Remaining ZAP events:' AS info, COUNT(*) AS count FROM "Events" WHERE "EventName" = 'ZAP';
"""

with open(r'C:\Projects\sk_checkin\cleanup_zap.sql', 'w') as f:
    f.write(cleanup_sql)

print("SQL file written. Execute with psql.")
