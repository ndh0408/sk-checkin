// TC-05: Soak — sustain moderate load for hours (default 2h, can bump to 24h via DURATION env).
// Detects memory leaks, connection leaks, GC pauses, log disk pressure, slow degradation.
//
// Run:  k6 run -e DURATION=2h perf-tests/scripts/tc05-soak.js
// Long: k6 run -e DURATION=24h perf-tests/scripts/tc05-soak.js
// Reset: psql -f perf-tests/data/reset-checkins.sql

import http from 'k6/http';
import { check, sleep } from 'k6';
import { BASE_URL, EVENT_ID, GUEST_COUNT } from './lib/config.js';
import { login, authHeaders } from './lib/auth.js';
import { buildQrToken } from './lib/qrtoken.js';

const DURATION = __ENV.DURATION || '2h';

export const options = {
    scenarios: {
        soak: {
            executor: 'constant-vus',
            vus: 30,
            duration: DURATION,
        },
    },
    thresholds: {
        // Soak-specific: watch for degradation over time (not just absolute p95).
        'http_req_duration': ['p(95)<500'],
        'http_req_failed': ['rate<0.01'],
    },
};

export function setup() {
    return { cookie: login() };
}

export default function (data) {
    const opts = authHeaders(data.cookie);
    // Random guest across the pool — some will collide with already-scanned and return 400.
    // That is fine for soak: the point is sustained traffic, not perfect semantics.
    const idx = Math.floor(Math.random() * GUEST_COUNT) + 1;

    const scan = http.post(
        `${BASE_URL}/api/checkin/scan`,
        JSON.stringify({ qrData: buildQrToken(idx), eventId: EVENT_ID }),
        { ...opts, tags: { name: 'checkin_scan' } }
    );
    check(scan, { 'scan not 5xx': (r) => r.status < 500 });

    http.get(`${BASE_URL}/api/checkin/stats?eventId=${EVENT_ID}`, {
        ...opts, tags: { name: 'checkin_stats' }
    });

    if (__ITER % 10 === 0) {
        http.get(`${BASE_URL}/api/guests/by-event?eventId=${EVENT_ID}&page=1&size=50`, {
            ...opts, tags: { name: 'guests_list' }
        });
    }

    sleep(2 + Math.random() * 2);
}
