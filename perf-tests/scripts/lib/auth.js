// Cookie-based login helpers.
// Login flow:
//   1. GET /Auth/Login → parse __RequestVerificationToken from HTML form and cookie
//   2. POST /Auth/Login (form-encoded) with username, password, token → response sets auth cookie
//   3. Return the full Cookie header string so VUs can reuse it without re-auth
//
// Rate limit: login is 5/min per IP — so we authenticate ONCE in setup() and share the cookie.

import http from 'k6/http';
import { check, fail } from 'k6';
import { BASE_URL, USERNAME, PASSWORD, BASE_HEADERS } from './config.js';

function extractFormToken(html) {
    const m = html.match(/name="__RequestVerificationToken"[^>]*value="([^"]+)"/);
    return m ? m[1] : null;
}

// Merge cookies from multiple responses into a single Cookie header.
// Uses the last-seen value for each cookie name.
function mergeCookies(...responses) {
    const out = {};
    for (const r of responses) {
        if (!r || !r.cookies) continue;
        for (const name of Object.keys(r.cookies)) {
            const arr = r.cookies[name];
            if (arr && arr.length) out[name] = arr[arr.length - 1].value;
        }
    }
    return Object.keys(out).map((k) => `${k}=${out[k]}`).join('; ');
}

export function login() {
    const getRes = http.get(`${BASE_URL}/Auth/Login`, {
        tags: { name: 'auth_get_login' },
        redirects: 5,
        headers: { ...BASE_HEADERS },
    });
    if (getRes.status !== 200) {
        fail(`GET /Auth/Login failed: ${getRes.status} body=${getRes.body?.slice(0, 200)}`);
    }
    const token = extractFormToken(getRes.body);
    if (!token) fail('Antiforgery token not found on login page');

    // Cookies from GET (antiforgery cookie) must be sent back on POST.
    const getCookieHeader = mergeCookies(getRes);

    const postRes = http.post(
        `${BASE_URL}/Auth/Login`,
        {
            Username: USERNAME,
            Password: PASSWORD,
            RememberMe: 'true',
            __RequestVerificationToken: token,
        },
        {
            tags: { name: 'auth_post_login' },
            redirects: 0,
            headers: { ...BASE_HEADERS, Cookie: getCookieHeader },
        }
    );
    check(postRes, { 'login 302': (r) => r.status === 302 });

    const cookieHeader = mergeCookies(getRes, postRes);
    if (!/SKAuth/.test(cookieHeader)) {
        fail(`Login did not produce auth cookie. status=${postRes.status} cookies=${cookieHeader}`);
    }
    return cookieHeader;
}

export function authHeaders(cookieHeader, extra = {}) {
    return {
        headers: Object.assign(
            {
                ...BASE_HEADERS,
                Cookie: cookieHeader,
                'Content-Type': 'application/json',
                Accept: 'application/json',
            },
            extra
        ),
    };
}
