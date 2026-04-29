// TC-08: DB pressure — deep-pagination, sort, and filter queries against the 3000-guest
// table. Targets the hot EF Core query paths to measure index effectiveness and connection
// pool pressure.
//
// Run: k6 run perf-tests/scripts/tc08-db-pressure.js

import http from 'k6/http';
import { check, sleep } from 'k6';
import { BASE_URL, EVENT_ID } from './lib/config.js';
import { login, authHeaders } from './lib/auth.js';

export const options = {
    scenarios: {
        db_queries: {
            executor: 'ramping-vus',
            startVUs: 0,
            stages: [
                { duration: '30s', target: 20 },
                { duration: '2m', target: 50 },
                { duration: '30s', target: 0 },
            ],
        },
    },
    thresholds: {
        'http_req_duration{name:guests_list}': ['p(95)<800'],
        'http_req_duration{name:guests_search}': ['p(95)<1000'],
        'http_req_duration{name:guests_not_checked}': ['p(95)<1500'],
    },
};

export function setup() {
    return { cookie: login() };
}

const SORTS = ['FullName', 'GuestCode', 'CheckinStatus', 'CreatedAt'];

export default function (data) {
    const opts = authHeaders(data.cookie);

    // Paged list — rotate through all pages (30 pages × 100 = 3000 guests)
    const page = (__ITER % 30) + 1;
    const sortBy = SORTS[__ITER % SORTS.length];
    http.get(
        `${BASE_URL}/api/guests/by-event?eventId=${EVENT_ID}&page=${page}&size=100&sortBy=${sortBy}`,
        { ...opts, tags: { name: 'guests_list' } }
    );

    // Search — hits LOWER(FullName) LIKE '%...%' (worst case for index)
    const search = `Guest ${1 + (__ITER % 3000)}`;
    http.get(
        `${BASE_URL}/api/guests/by-event?eventId=${EVENT_ID}&page=1&size=20&search=${encodeURIComponent(search)}`,
        { ...opts, tags: { name: 'guests_search' } }
    );

    // Not-checked-in list (no paging — returns everything still pending, expensive)
    const nci = http.get(
        `${BASE_URL}/api/guests/not-checked-in?eventId=${EVENT_ID}`,
        { ...opts, tags: { name: 'guests_not_checked' } }
    );
    check(nci, { 'not-checked 200': (r) => r.status === 200 });

    sleep(0.5);
}
