// TC-04: Spike — simulate sudden burst when event doors open and 200+ guests arrive at once.
// Goes from 0 → 300 VUs in 10s, holds 1min, drops to 0. Tests queue/backpressure behavior.
//
// Run: k6 run perf-tests/scripts/tc04-spike.js
// Reset: psql -f perf-tests/data/reset-checkins.sql

import http from 'k6/http';
import { check, sleep } from 'k6';
import { BASE_URL, EVENT_ID, GUEST_COUNT } from './lib/config.js';
import { login, authHeaders } from './lib/auth.js';
import { buildQrToken } from './lib/qrtoken.js';

export const options = {
    stages: [
        { duration: '10s', target: 300 },  // sudden spike
        { duration: '1m', target: 300 },   // hold at spike
        { duration: '20s', target: 0 },    // drop
    ],
    thresholds: {
        'http_req_duration{name:checkin_scan}': ['p(95)<2000'],
        'http_req_failed': ['rate<0.05'],  // <5% failures tolerated during spike
    },
};

export function setup() {
    return { cookie: login() };
}

export default function (data) {
    const opts = authHeaders(data.cookie);
    const idx = ((__VU - 1) * 5 + __ITER) % GUEST_COUNT + 1;

    const scan = http.post(
        `${BASE_URL}/api/checkin/scan`,
        JSON.stringify({ qrData: buildQrToken(idx), eventId: EVENT_ID }),
        { ...opts, tags: { name: 'checkin_scan' } }
    );
    check(scan, { 'scan not 5xx': (r) => r.status < 500 });
    sleep(0.5);
}
