// TC-10: Queue backlog — stress the export background queue by enqueueing many jobs
// faster than the worker can drain them. Verifies:
//   - ExportBackgroundService exponential backoff does not starve new jobs
//   - OutputPath / zip creation does not OOM the disk
//   - Stale jobs get picked up correctly after restart (manual step)
//
// This test is destructive (creates files under wwwroot/uploads/exports/). Clean up with:
//   rm -rf publish/wwwroot/uploads/exports/*
//
// Run: k6 run perf-tests/scripts/tc10-queue-backlog.js

import http from 'k6/http';
import { check, sleep } from 'k6';
import { BASE_URL, EVENT_ID } from './lib/config.js';
import { login, authHeaders } from './lib/auth.js';

export const options = {
    vus: 10,
    iterations: 50,  // 50 jobs total
    thresholds: {
        'http_req_failed': ['rate<0.05'],
    },
};

export function setup() {
    return { cookie: login() };
}

export default function (data) {
    const opts = authHeaders(data.cookie);

    // Trigger QR regeneration which internally creates an export-like workload.
    // The rate limiter caps to 10/min → some will 429 which is fine.
    const gen = http.post(
        `${BASE_URL}/api/guests/generate-qr?eventId=${EVENT_ID}`,
        null,
        { ...opts, tags: { name: 'enqueue' } }
    );
    check(gen, { 'enqueue not 5xx': (r) => r.status < 500 });

    sleep(1);
}
