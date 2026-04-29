// TC-09: Memory leak detection — long-duration low-concurrency soak focused on
// object allocation hot paths. Pair with dotnet-counters watching Gen0/Gen1/Gen2 heap
// and working set over time. Expect FLAT or sawtooth — NOT monotonic growth.
//
// Run:
//   dotnet-counters monitor -p <pid> --counters System.Runtime
//   k6 run -e DURATION=30m perf-tests/scripts/tc09-memory.js

import http from 'k6/http';
import { check, sleep } from 'k6';
import { BASE_URL, EVENT_ID, GUEST_COUNT } from './lib/config.js';
import { login, authHeaders } from './lib/auth.js';
import { buildQrToken } from './lib/qrtoken.js';

const DURATION = __ENV.DURATION || '30m';

export const options = {
    scenarios: {
        mem: {
            executor: 'constant-vus',
            vus: 10,
            duration: DURATION,
        },
    },
    thresholds: {
        'http_req_failed': ['rate<0.02'],
    },
};

export function setup() {
    return { cookie: login() };
}

export default function (data) {
    const opts = authHeaders(data.cookie);
    const idx = Math.floor(Math.random() * GUEST_COUNT) + 1;

    // Rotate through allocation-heavy paths
    const pick = __ITER % 4;
    if (pick === 0) {
        http.post(
            `${BASE_URL}/api/checkin/scan`,
            JSON.stringify({ qrData: buildQrToken(idx), eventId: EVENT_ID }),
            { ...opts, tags: { name: 'scan' } }
        );
    } else if (pick === 1) {
        http.get(`${BASE_URL}/api/guests/by-event?eventId=${EVENT_ID}&page=1&size=500`,
            { ...opts, tags: { name: 'big_list' } });
    } else if (pick === 2) {
        http.get(`${BASE_URL}/api/checkin/recent?eventId=${EVENT_ID}&count=100`,
            { ...opts, tags: { name: 'recent' } });
    } else {
        http.get(`${BASE_URL}/api/checkin/stats?eventId=${EVENT_ID}`,
            { ...opts, tags: { name: 'stats' } });
    }

    sleep(1);
}
