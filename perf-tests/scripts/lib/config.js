// Shared config for all k6 tests
// Override via env vars: k6 run -e BASE_URL=https://checkin.gianguyen.cloud script.js

// SKCheckin runs under NSSM at http://127.0.0.1:5001 (ASPNETCORE_URLS).
// Production Antiforgery.SecurePolicy=Always + AllowedHosts=checkin.gianguyen.cloud,
// so we must forge Host and X-Forwarded-Proto headers to hit it directly (bypassing
// the Cloudflare tunnel, which would skew perf results).
export const BASE_URL = __ENV.BASE_URL || 'http://127.0.0.1:5001';
export const FORWARD_HOST = __ENV.FORWARD_HOST || 'checkin.gianguyen.cloud';

// Default headers every request must carry when hitting local Kestrel directly.
export const BASE_HEADERS = {
    Host: FORWARD_HOST,
    'X-Forwarded-Proto': 'https',
    'X-Forwarded-For': '127.0.0.1',
};
export const USERNAME = __ENV.PERF_USER || 'perftest@skcheckin.test';
export const PASSWORD = __ENV.PERF_PASS || 'PerfTest@2026';
export const EVENT_ID = __ENV.PERF_EVENT_ID || '22222222-2222-2222-2222-222222222222';
export const EVENT_CODE = 'PERF-TEST';
export const QR_SECRET = 'perf-test-secret-fixed-for-reproducibility-only';
export const GUEST_COUNT = 3000;
export const GUEST_ID_PREFIX = '33333333-3333-3333-3333-';

// Deterministic guest id by 1-based index (matches seed-test-data.sql)
export function guestIdByIndex(idx) {
    return GUEST_ID_PREFIX + idx.toString(16).padStart(12, '0');
}
export function invitationCodeByIndex(idx) {
    return 'PERF-INV-' + idx.toString().padStart(5, '0');
}
