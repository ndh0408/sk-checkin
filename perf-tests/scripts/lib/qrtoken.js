// Build QR token matching QrCodeService.GenerateQrToken:
//   eventId|guestId|invitationCode|Base64(HMACSHA256(payload, qrSecret))
import crypto from 'k6/crypto';
import { EVENT_ID, QR_SECRET, guestIdByIndex, invitationCodeByIndex } from './config.js';

export function buildQrToken(guestIndex) {
    const guestId = guestIdByIndex(guestIndex);
    const inv = invitationCodeByIndex(guestIndex);
    const payload = `${EVENT_ID}|${guestId}|${inv}`;
    const sig = crypto.hmac('sha256', QR_SECRET, payload, 'base64');
    return `${payload}|${sig}`;
}
