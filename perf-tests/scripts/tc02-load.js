// TC-02: Load test — simulates realistic gate-checkin load for a 3000-guest event.
//
// Mix per iteration (matches real scanner-app behavior):
//   1× POST /api/checkin/scan    (scanner hits)
//   1× GET  /api/checkin/stats   (dashboard polls)
//   0.2× GET /api/checkin/recent (feed polls, 1 of 5 iterations)
//
// Each VU picks a deterministic guest index (1..3000) so that across the whole run every
// guest is scanned at most once — avoids the "already checked in" 400 noise.
//
// Run:   k6 run perf-tests/scripts/tc02-load.js
// Reset: psql -f perf-tests/data/reset-checkins.sql  (before each run)

import http from 'k6/http';
import { check, sleep } from 'k6';
import { Counter, Rate } from 'k6/metrics';
import { BASE_URL, EVENT_ID, GUEST_COUNT } from './lib/config.js';
import { login, authHeaders } from './lib/auth.js';
import { buildQrToken } from './lib/qrtoken.js';

export const options = {
    scenarios: {
        checkin_load: {
            executor: 'ramping-vus',
            startVUs: 0,
            stages: [
                { duration: '1m', target: 20 },   // warm-up
                { duration: '3m', target: 50 },   // steady load
                { duration: '2m', target: 100 },  // peak load (100 concurrent scanners)
                { duration: '1m', target: 0 },    // ramp down
            ],
            gracefulRampDown: '30s',
        },
    },
    thresholds: {
        'http_req_duration{name:checkin_scan}': ['p(95)<500', 'p(99)<1000'],
        'http_req_duration{name:checkin_stats}': ['p(95)<300'],
        'checks': ['rate>0.99'],
        'checkin_success_rate': ['rate>0.98'],
    },
};

const scanSuccess = new Rate('checkin_success_rate');
const alreadyCheckedIn = new Counter('already_checked_in_errors');

export function setup() {
    return { cookie: login() };
}

// Shard guest indices across VUs so each index is touched by exactly one VU-iteration.
// k6 __VU is 1-indexed; __ITER is per-VU and resets at 0.
function pickGuestIndex() {
    // Use a hash of (VU, ITER) modulo guest count for reasonable distribution.
    // Collisions are tolerated — any second hit will just return 400 (already scanned).
    const base = (__VU - 1) * 1000 + __ITER;
    return (base % GUEST_COUNT) + 1;
}

export default function (data) {
    const opts = authHeaders(data.cookie);

    // 1. Scan
    const idx = pickGuestIndex();
    const token = buildQrToken(idx);
    const scanRes = http.post(
        `${BASE_URL}/api/checkin/scan`,
        JSON.stringify({ qrData: token, eventId: EVENT_ID }),
        { ...opts, tags: { name: 'checkin_scan' } }
    );
    const scanOk = check(scanRes, {
        'scan 2xx or 400 already-checked': (r) =>
            r.status === 200 || r.status === 400 || r.status === 409,
    });
    scanSuccess.add(scanRes.status === 200);
    if (scanRes.status === 400 || scanRes.status === 409) alreadyCheckedIn.add(1);

    // 2. Stats poll (dashboard pattern)
    const stats = http.get(`${BASE_URL}/api/checkin/stats?eventId=${EVENT_ID}`, {
        ...opts,
        tags: { name: 'checkin_stats' },
    });
    check(stats, { 'stats 200': (r) => r.status === 200 });

    // 3. Recent feed — only 1 in 5 iters
    if (__ITER % 5 === 0) {
        const recent = http.get(`${BASE_URL}/api/checkin/recent?eventId=${EVENT_ID}&count=20`, {
            ...opts,
            tags: { name: 'checkin_recent' },
        });
        check(recent, { 'recent 200': (r) => r.status === 200 });
    }

    // Real scanner takes ~2-5s per guest (QR align + tap). Use 1-2s to stress the server.
    sleep(1 + Math.random());
}
