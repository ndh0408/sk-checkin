// TC-07: Import/Export pressure — exercise the long-running background operations.
// Kicks off QR image export jobs in bulk and polls status.
//
// Run: k6 run perf-tests/scripts/tc07-import-export.js
//
// NOTE: Import test (Excel upload) is not automated here — it requires a multipart file
// upload and is destructive. Run manually via the UI or extend this script with a fixture.

import http from 'k6/http';
import { check, sleep } from 'k6';
import { BASE_URL, EVENT_ID } from './lib/config.js';
import { login, authHeaders } from './lib/auth.js';

export const options = {
    vus: 5,
    duration: '5m',
    thresholds: {
        'http_req_failed': ['rate<0.02'],
        'http_req_duration{name:generate_qr}': ['p(95)<5000'],
    },
};

export function setup() {
    return { cookie: login() };
}

export default function (data) {
    const opts = authHeaders(data.cookie);

    // 1. Regenerate QR tokens for all guests (rate-limited to 10/min — most VUs will 429)
    const gen = http.post(
        `${BASE_URL}/api/guests/generate-qr?eventId=${EVENT_ID}`,
        null,
        { ...opts, tags: { name: 'generate_qr' } }
    );
    check(gen, { 'gen-qr not 5xx': (r) => r.status < 500 });

    // 2. Paged guest list read (simulates export page loading)
    for (let page = 1; page <= 10; page++) {
        const list = http.get(
            `${BASE_URL}/api/guests/by-event?eventId=${EVENT_ID}&page=${page}&size=100`,
            { ...opts, tags: { name: 'guests_page' } }
        );
        check(list, { 'page 200': (r) => r.status === 200 });
    }

    sleep(5);
}
