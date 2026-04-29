// TC-06: Auth throughput — how many concurrent logins can the server handle?
// Intentionally hits /Auth/Login from many VUs. Will trip the rate limiter (5/min/IP)
// on the 6th attempt from the same IP — this is the expected behavior and the point of
// the test: verify rate limiter kicks in and does not 5xx.
//
// Run: k6 run perf-tests/scripts/tc06-auth.js

import http from 'k6/http';
import { check, sleep } from 'k6';
import { BASE_URL, USERNAME, PASSWORD, BASE_HEADERS } from './lib/config.js';

export const options = {
    vus: 20,
    duration: '2m',
    thresholds: {
        // Most will be rate-limited — we just want zero 5xx.
        'http_req_failed{expected_response:true}': ['rate<0.01'],
        'rate_limit_hits': ['count>50'],  // prove limiter engaged
    },
};

import { Counter } from 'k6/metrics';
const rateLimitHits = new Counter('rate_limit_hits');
const loginSuccess = new Counter('login_success');

function extractToken(html) {
    const m = html.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/);
    return m ? m[1] : null;
}

export default function () {
    const getRes = http.get(`${BASE_URL}/Auth/Login`, {
        headers: { ...BASE_HEADERS },
        tags: { name: 'auth_get' },
    });
    if (getRes.status === 429) { rateLimitHits.add(1); sleep(5); return; }

    const token = extractToken(getRes.body);
    if (!token) return;

    const cookieHeader = Object.keys(getRes.cookies)
        .map((k) => `${k}=${getRes.cookies[k][0].value}`).join('; ');

    const post = http.post(
        `${BASE_URL}/Auth/Login`,
        {
            Username: USERNAME,
            Password: PASSWORD,
            RememberMe: 'false',
            __RequestVerificationToken: token,
        },
        {
            headers: { ...BASE_HEADERS, Cookie: cookieHeader },
            redirects: 0,
            tags: { name: 'auth_post' },
        }
    );

    if (post.status === 429) rateLimitHits.add(1);
    else if (post.status === 302) loginSuccess.add(1);

    check(post, { 'auth not 5xx': (r) => r.status < 500 });
    sleep(1);
}
