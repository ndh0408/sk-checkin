// TC-01: Smoke test — 1 VU, 30s. Verifies all endpoints respond 200 before heavier tests.
// Run: k6 run perf-tests/scripts/tc01-smoke.js
import http from 'k6/http';
import { check, sleep } from 'k6';
import { BASE_URL, EVENT_ID } from './lib/config.js';
import { login, authHeaders } from './lib/auth.js';

export const options = {
    vus: 1,
    duration: '30s',
    thresholds: {
        http_req_failed: ['rate<0.01'],
        http_req_duration: ['p(95)<1000'],
    },
};

export function setup() {
    return { cookie: login() };
}

export default function (data) {
    const opts = authHeaders(data.cookie);

    const stats = http.get(`${BASE_URL}/api/checkin/stats?eventId=${EVENT_ID}`, { ...opts, tags: { name: 'checkin_stats' } });
    check(stats, { 'stats 200': (r) => r.status === 200 });

    const recent = http.get(`${BASE_URL}/api/checkin/recent?eventId=${EVENT_ID}&count=20`, { ...opts, tags: { name: 'checkin_recent' } });
    check(recent, { 'recent 200': (r) => r.status === 200 });

    const guests = http.get(`${BASE_URL}/api/guests/by-event?eventId=${EVENT_ID}&page=1&size=20`, { ...opts, tags: { name: 'guests_list' } });
    check(guests, { 'guests 200': (r) => r.status === 200 });

    const events = http.get(`${BASE_URL}/api/events?page=1&pageSize=20`, { ...opts, tags: { name: 'events_list' } });
    check(events, { 'events 200': (r) => r.status === 200 });

    sleep(1);
}
