-- Perf Test Seed Data
-- Creates: 1 test admin user, 1 test event, 3000 guests ready to checkin
-- Idempotent: DELETE + INSERT

-- Requires pgcrypto extension for hmac()
CREATE EXTENSION IF NOT EXISTS pgcrypto;

BEGIN;

-- Constants (hardcode for simplicity)
-- Test User: perftest@skcheckin.test / PerfTest@2026 (BCrypt hashed)
-- Test Event: 'PERF-TEST' code
-- Run this script to reset perf test data

-- Cleanup previous test data
DELETE FROM "Checkins" WHERE "EventId" IN (SELECT "Id" FROM "Events" WHERE "EventCode" = 'PERF-TEST');
DELETE FROM "Guests" WHERE "EventId" IN (SELECT "Id" FROM "Events" WHERE "EventCode" = 'PERF-TEST');
DELETE FROM "EventUsers" WHERE "EventId" IN (SELECT "Id" FROM "Events" WHERE "EventCode" = 'PERF-TEST');
DELETE FROM "Events" WHERE "EventCode" = 'PERF-TEST';
DELETE FROM "Users" WHERE "Username" = 'perftest@skcheckin.test';

-- Create test admin user
-- Password: PerfTest@2026
-- BCrypt hash generated via: BCrypt.Net.BCrypt.HashPassword("PerfTest@2026")
INSERT INTO "Users" (
    "Id", "Username", "Email", "FullName", "PasswordHash", "Role",
    "IsActive", "IsPasswordSet", "FailedLoginCount",
    "CreatedAt", "CreatedBy", "IsDeleted"
) VALUES (
    '11111111-1111-1111-1111-111111111111',
    'perftest@skcheckin.test',
    'perftest@skcheckin.test',
    'Perf Test Admin',
    '$2a$11$cWWC1sFsUV9Ssr9tvfBqZuEoUxXOLs27ZmxvPCgy7LfscPwx87vMC',
    0,  -- UserRole.Admin = 0
    true,
    true,
    0,
    NOW() AT TIME ZONE 'UTC',
    'system',
    false
);

-- Create test event (Active, checkin window open now - 2h to now + 10h)
INSERT INTO "Events" (
    "Id", "EventCode", "EventName", "Description",
    "EventDate", "EventEndDate", "Venue",
    "Status", "TotalGuestCount", "TotalSlotCount",
    "QrSecret",
    "CheckinStartTime", "CheckinEndTime",
    "CreatedAt", "CreatedBy", "IsDeleted"
) VALUES (
    '22222222-2222-2222-2222-222222222222',
    'PERF-TEST',
    'Performance Test Event 3000 Guests',
    'Seeded for load testing — do not use in production',
    (NOW() AT TIME ZONE 'UTC') + INTERVAL '1 hour',
    (NOW() AT TIME ZONE 'UTC') + INTERVAL '10 hours',
    'Test Venue',
    1,  -- EventStatus.Active = 1
    3000,
    9000,
    'perf-test-secret-fixed-for-reproducibility-only',
    (NOW() AT TIME ZONE 'UTC') - INTERVAL '2 hours',
    (NOW() AT TIME ZONE 'UTC') + INTERVAL '12 hours',
    NOW() AT TIME ZONE 'UTC',
    'perftest@skcheckin.test',
    false
);

-- Insert 3000 guests with deterministic codes and pre-computed QR tokens
-- QR token format (matches QrCodeService.GenerateQrToken):
--   eventId|guestId|invitationCode|Base64(HMACSHA256(payload, qrSecret))
INSERT INTO "Guests" (
    "Id", "EventId", "GuestCode", "FullName",
    "SlotCount", "CompanionCount",
    "InvitationCode", "QrToken", "QrGeneratedAt",
    "CheckinStatus", "IsVip",
    "CreatedAt", "CreatedBy", "IsDeleted"
)
SELECT
    guest_id,
    event_id,
    'PERF-G-' || LPAD(gs::text, 5, '0'),
    'Perf Guest ' || gs,
    CASE WHEN gs % 10 = 0 THEN 3 WHEN gs % 5 = 0 THEN 2 ELSE 1 END,
    0,
    inv_code,
    -- eventId|guestId|invitationCode|HMAC
    event_id::text || '|' || guest_id::text || '|' || inv_code || '|' ||
        encode(hmac(event_id::text || '|' || guest_id::text || '|' || inv_code,
                    'perf-test-secret-fixed-for-reproducibility-only', 'sha256'), 'base64'),
    NOW() AT TIME ZONE 'UTC',
    0,  -- CheckinStatus.NotCheckedIn
    false,
    NOW() AT TIME ZONE 'UTC',
    'perftest@skcheckin.test',
    false
FROM (
    SELECT gs,
           '22222222-2222-2222-2222-222222222222'::uuid AS event_id,
           ('33333333-3333-3333-3333-' || LPAD(TO_HEX(gs), 12, '0'))::uuid AS guest_id,
           'PERF-INV-' || LPAD(gs::text, 5, '0') AS inv_code
    FROM generate_series(1, 3000) AS gs
) AS g;

COMMIT;

-- Verify
SELECT
    (SELECT COUNT(*) FROM "Users" WHERE "Username" = 'perftest@skcheckin.test') AS test_users,
    (SELECT COUNT(*) FROM "Events" WHERE "EventCode" = 'PERF-TEST') AS test_events,
    (SELECT COUNT(*) FROM "Guests" WHERE "EventId" = '22222222-2222-2222-2222-222222222222') AS test_guests;
