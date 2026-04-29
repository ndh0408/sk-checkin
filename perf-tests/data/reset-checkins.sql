-- Reset all checkins for PERF-TEST event back to NotCheckedIn.
-- Run between destructive tests so each run starts from a clean state.
BEGIN;
DELETE FROM "Checkins" WHERE "EventId" = '22222222-2222-2222-2222-222222222222';
UPDATE "Guests"
   SET "CheckinStatus" = 0,
       "CheckinTime"  = NULL,
       "CheckinBy"    = NULL,
       "CheckinGate"  = NULL
 WHERE "EventId" = '22222222-2222-2222-2222-222222222222';
COMMIT;

SELECT COUNT(*) FILTER (WHERE "CheckinStatus" = 0) AS not_checked,
       COUNT(*) FILTER (WHERE "CheckinStatus" > 0) AS checked
  FROM "Guests"
 WHERE "EventId" = '22222222-2222-2222-2222-222222222222';
