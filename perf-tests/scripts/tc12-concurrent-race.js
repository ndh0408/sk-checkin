// TC-12: Concurrent race — many VUs scan the SAME guest simultaneously to verify
// the serializable-isolation + retry-on-40001 logic in CheckinService prevents double
// checkin. Exactly ONE request should succeed per guest; all others should return 400
// "already checked in", NEVER 500, and NEVER create duplicate Checkins rows.
//
// Run:
//   psql -f perf-tests/data/reset-checkins.sql
//   k6 run perf-tests/scripts/tc12-concurrent-race.js
//   psql -c "SELECT \"GuestId\", COUNT(*) FROM \"Checkins\" GROUP BY 1 HAVING COUNT(*) > 1"
//   # ^ must return 0 rows

import http from 'k6/http';
import { check, sleep } from 'k6';
import { Counter } from 'k6/metrics';
import { BASE_URL, EVENT_ID } from './lib/config.js';
import { login, authHeaders } from './lib/auth.js';
import { buildQrToken } from './lib/qrtoken.js';

// Race on 5 specific guests (indices 1-5). Each guest hit by 4 concurrent VUs.
// Total concurrent attempts = 20, fits inside the 10 req/s rate-limit window when paced
// across 2 seconds. The point is to verify the DB-level Serializable+RowVersion+retry
// logic prevents double-checkin — NOT to stress the rate limiter.
const RACE_GUESTS = 5;
const VUS_PER_GUEST = 4;

export const options = {
    scenarios: {
        race: {
            executor: 'shared-iterations',
            vus: RACE_GUESTS * VUS_PER_GUEST,
            iterations: RACE_GUESTS * VUS_PER_GUEST,
            maxDuration: '2m',
        },
    },
    thresholds: {
        // The real assertion is "no duplicate Checkins rows in DB" — verified via SQL after the run.
        // From k6's view we only assert: no 5xx ever, and at least one race winner succeeded.
        // (Rate limiter (10/sec) will suppress many requests and that is fine — this test is about
        // database-level race protection, not rate limit tuning.)
        'race_5xx': ['count==0'],
        'race_success': ['count>=1'],
    },
};

const raceSuccess = new Counter('race_success');
const raceLost = new Counter('race_lost');
const race5xx = new Counter('race_5xx');

export function setup() {
    return { cookie: login() };
}

export default function (data) {
    const opts = authHeaders(data.cookie);
    // Iteration N targets guest index (N % RACE_GUESTS) + 1
    const guestIdx = (__ITER % RACE_GUESTS) + 1;
    const token = buildQrToken(guestIdx);

    const res = http.post(
        `${BASE_URL}/api/checkin/scan`,
        JSON.stringify({ qrData: token, eventId: EVENT_ID }),
        { ...opts, tags: { name: 'race_scan' } }
    );

    if (res.status === 200) raceSuccess.add(1);
    else if (res.status === 400 || res.status === 409) raceLost.add(1);
    else if (res.status === 429) { /* rate-limited — not the race we're testing */ }
    else if (res.status >= 500) race5xx.add(1);

    check(res, {
        'no 5xx under race': (r) => r.status < 500,
    });
}
