// TC-03: Stress test — ramp the VU count up a ladder until the server breaks.
// Finds the breaking point (when error rate spikes or latency p95 > 2s).
//
// Run: k6 run perf-tests/scripts/tc03-stress.js
// Reset between runs: psql -f perf-tests/data/reset-checkins.sql

import http from 'k6/http';
import { check, sleep } from 'k6';
import { BASE_URL, EVENT_ID, GUEST_COUNT } from './lib/config.js';
import { login, authHeaders } from './lib/auth.js';
import { buildQrToken } from './lib/qrtoken.js';

export const options = {
    stages: [
        { duration: '1m', target: 50 },
        { duration: '2m', target: 100 },
        { duration: '2m', target: 200 },
        { duration: '2m', target: 400 },
        { duration: '2m', target: 800 },
        { duration: '1m', target: 0 },
    ],
    thresholds: {
        // No hard thresholds — we WANT to observe the breaking point, not fail on it.
        'http_req_duration': ['p(95)<5000'],
    },
};

export function setup() {
    return { cookie: login() };
}

export default function (data) {
    const opts = authHeaders(data.cookie);
    const idx = ((__VU - 1) * 10 + __ITER) % GUEST_COUNT + 1;

    const scan = http.post(
        `${BASE_URL}/api/checkin/scan`,
        JSON.stringify({ qrData: buildQrToken(idx), eventId: EVENT_ID }),
        { ...opts, tags: { name: 'checkin_scan' } }
    );
    check(scan, { 'scan not 5xx': (r) => r.status < 500 });

    if (__ITER % 3 === 0) {
        http.get(`${BASE_URL}/api/checkin/stats?eventId=${EVENT_ID}`, {
            ...opts, tags: { name: 'checkin_stats' }
        });
    }
    sleep(0.5 + Math.random() * 0.5);
}
