# BÁO CÁO ĐÁNH GIÁ BẢO MẬT TOÀN DIỆN
## Hệ thống: checkin.gianguyen.cloud (SK Checkin / Gia Nguyễn APT)
## Ngày: 2026-04-06
## Đánh giá bởi: Security Audit Agent

---

# PHẦN 1 — EXECUTIVE SUMMARY

## Đánh giá tổng quan
Hệ thống đang ở mức **KHÁ** (Above Average) cho một ứng dụng nội bộ, nhưng **CHƯA ĐẠT** mức enterprise-grade production. Kiến trúc bảo mật cơ bản tốt (BCrypt, lockout, rate limiting, CSRF, role-based auth), nhưng có một số lỗ hổng cấu hình nghiêm trọng cần sửa ngay.

## Điểm số tổng thể: 62/100

| Nhóm | Điểm | Đánh giá |
|------|-------|----------|
| Transport Security | 7/10 | HSTS có (Cloudflare), nhưng redirect HTTPS→HTTP ở app level |
| Authentication | 8/10 | BCrypt + lockout + rate limit, thiếu MFA |
| Authorization | 7/10 | Role + event-scoped tốt, thiếu resource ownership check ở vài endpoint |
| Session Security | 8/10 | Cookie cấu hình tốt, SameSite Strict, HttpOnly |
| App Hardening | 6/10 | CSP có nhưng unsafe-inline, thiếu Permissions-Policy |
| Deployment Security | 4/10 | Credentials hardcode, JWT secret placeholder, health endpoint public |
| Production Readiness | 5/10 | Thiếu ForwardedHeaders, logging PII risk, no secret management |

## 5 rủi ro lớn nhất cần xử lý NGAY

1. **CRITICAL** — Redirect HTTPS → HTTP trong location header (app không nhận đúng scheme qua Cloudflare Tunnel)
2. **CRITICAL** — Database password hardcode trong appsettings.json (6 files)
3. **CRITICAL** — JWT Secret vẫn là placeholder "CHANGE_ME..." trong production
4. **HIGH** — Health endpoint `/health` public không cần auth
5. **HIGH** — Thiếu `UseForwardedHeaders()` khiến Request.Scheme sai sau reverse proxy

---

# PHẦN 2 — ATTACK SURFACE REVIEW

## Phát hiện từ Public Surface

### Redirect HTTPS → HTTP (CRITICAL)
```
GET https://checkin.gianguyen.cloud/
→ 302 Found
→ Location: http://checkin.gianguyen.cloud/Auth/Login?ReturnUrl=%2F
```
**App redirect về HTTP** thay vì HTTPS. Đây là dấu hiệu rõ ràng thiếu `UseForwardedHeaders()`. App Kestrel thấy `Request.Scheme = http` vì Cloudflare Tunnel forward request qua HTTP nội bộ.

### Endpoints Public phát hiện
| Endpoint | Status | Vấn đề |
|----------|--------|--------|
| `/Auth/Login` | 200 | Login page, OK |
| `/Auth/AccessDenied` | 200 | OK |
| `/Home/Error` | 200 | OK |
| `/health` | 200 "Healthy" | **Không cần auth** - lộ trạng thái DB |
| `/swagger` | 404 | Tốt - không expose |
| `/robots.txt` | 200 | Cloudflare default, OK |
| `/hubs/checkin` | Yêu cầu WebSocket | OK, có auth |
| `/hubs/dashboard` | Yêu cầu WebSocket | OK, có auth |

### Security Headers (từ response)
- ✅ `X-Content-Type-Options: nosniff`
- ✅ `X-Frame-Options: SAMEORIGIN`
- ✅ `X-XSS-Protection: 1; mode=block`
- ✅ `Referrer-Policy: strict-origin-when-cross-origin`
- ✅ `Content-Security-Policy` (có nhưng yếu - unsafe-inline)
- ✅ `Strict-Transport-Security: max-age=31536000; includeSubDomains; preload` (từ Cloudflare)
- ✅ Rate limit headers hiện diện
- ⚠️ `Server: cloudflare` (Cloudflare strip server banner của Kestrel, tốt)
- ❌ Thiếu `Permissions-Policy`
- ❌ Thiếu `Cross-Origin-Opener-Policy`
- ❌ Thiếu `Cross-Origin-Resource-Policy`

### Cookie (từ login response)
- ✅ `__SK_Auth` cookie
- ✅ `HttpOnly`
- ✅ `SameSite=Strict`
- ⚠️ `Secure` flag có nhưng app redirect về HTTP nên browser có thể không set

---

# PHẦN 3 — HTTPS / TLS / REVERSE PROXY / TUNNEL AUDIT

## CRITICAL: Thiếu ForwardedHeaders

**Bằng chứng:** Response header `Location: http://checkin.gianguyen.cloud/Auth/Login` — app redirect về HTTP.

**Nguyên nhân:** Cloudflare Tunnel forward request qua HTTP nội bộ (127.0.0.1:5001). Kestrel nhận request với `Request.Scheme = "http"`. `UseHttpsRedirection()` trong Program.cs chạy nhưng thấy scheme đã là http nên redirect controller cũng dùng http.

**Ảnh hưởng:**
- Cookie có `Secure` flag nhưng redirect về HTTP → browser không gửi cookie → login loop tiềm ẩn
- HSTS từ Cloudflare cứu vì browser tự upgrade HTTP→HTTPS, nhưng đây là band-aid
- Các URL tạo trong app (Url.Action, RedirectToAction) đều dùng http scheme

**Config hiện tại trong cloudflared:**
```yaml
- hostname: checkin.gianguyen.cloud
  service: http://127.0.0.1:5001
```

**FIX cần thiết trong Program.cs (thêm TRƯỚC UseHttpsRedirection):**
```csharp
// PHẢI thêm dòng này
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
    KnownNetworks = { }, // Clear defaults to trust all
    KnownProxies = { }   // Clear defaults to trust Cloudflare
});
```

Và trong `ConfigureServices`:
```csharp
using Microsoft.AspNetCore.HttpOverrides;
```

**Cách verify:** Sau khi fix, `curl -sI https://checkin.gianguyen.cloud/` phải trả `Location: https://...`

---

# PHẦN 4 — SECURITY HEADERS AUDIT

| Header | Trạng thái | Đánh giá |
|--------|-----------|----------|
| Strict-Transport-Security | ✅ Có (Cloudflare) | max-age=31536000; includeSubDomains; preload - tốt |
| Content-Security-Policy | ⚠️ Yếu | `script-src 'unsafe-inline'` cho phép XSS |
| X-Content-Type-Options | ✅ nosniff | Tốt |
| Referrer-Policy | ✅ strict-origin-when-cross-origin | Tốt |
| X-Frame-Options | ✅ SAMEORIGIN | Tốt |
| X-XSS-Protection | ✅ 1; mode=block | Deprecated nhưng không hại |
| Permissions-Policy | ❌ Thiếu | Cần thêm |
| Cache-Control | ❌ Thiếu cho authenticated pages | Nên thêm `no-store` |
| Cross-Origin-Opener-Policy | ❌ Thiếu | Nên thêm `same-origin` |

**CSP chi tiết:**
```
script-src 'self' 'unsafe-inline' https://cdn.tailwindcss.com https://cdn.jsdelivr.net https://cdnjs.cloudflare.com https://unpkg.com
```
- `'unsafe-inline'` là điểm yếu lớn nhất - cho phép inline script injection
- CDN domains trusted là hợp lý cho Tailwind/Chart.js/SignalR
- `connect-src 'self' wss: ws:` — `ws:` không cần thiết trong production (chỉ cần `wss:`)

---

# PHẦN 5 — AUTHENTICATION AUDIT

### Điểm mạnh
- ✅ BCrypt password hashing
- ✅ Timing attack mitigation (hash dù user không tồn tại)
- ✅ Generic error message "Tên đăng nhập hoặc mật khẩu không đúng"
- ✅ Account lockout: 5 failed attempts → 15 min lockout
- ✅ Rate limit: 5 login/minute
- ✅ Strong password policy: uppercase + lowercase + digit + special + min 8 chars
- ✅ CSRF protection trên login form
- ✅ `Url.IsLocalUrl()` validation cho ReturnUrl (chống open redirect)
- ✅ Refresh token hashed SHA256 trước khi lưu DB

### Điểm yếu
- ❌ Không có MFA/2FA
- ❌ Không có CAPTCHA/anti-bot sau nhiều failed attempts
- ⚠️ SlidingExpiration=true + không có absolute expiration → session sống vĩnh viễn nếu user active
- ⚠️ Cookie ExpireTimeSpan=60min nhưng AuthController set IsPersistent=true, ExpiresUtc=8 hours → inconsistent
- ⚠️ Logout chỉ SignOut cookie + clear RefreshToken, không invalidate session phía server

### Khuyến nghị
1. Thêm absolute expiration 8h bên cạnh sliding 60min
2. Thêm CAPTCHA sau 3 failed login attempts
3. Xem xét MFA cho Admin/QuanLy roles

---

# PHẦN 6 — AUTHORIZATION / ACCESS CONTROL AUDIT

### Kiến trúc hiện tại
- 4 roles: Admin > QuanLy > DoiTac > NhanVien
- Event-scoped authorization qua `EventAccessFilter`
- `IEventAuthorizationService` kiểm tra `EventUser` record

### Điểm mạnh
- ✅ Admin bypass hợp lý
- ✅ QuanLy chỉ truy cập event do mình tạo (CreatedBy check)
- ✅ DoiTac/NhanVien cần EventUser record
- ✅ Checkin API kiểm tra QR thuộc đúng event
- ✅ Serializable isolation level cho checkin (chống race condition)

### Điểm yếu
- ⚠️ `update-seat` endpoint chỉ yêu cầu Scanner policy, **không có EventAccessFilter** → Scanner role có thể update seat cho guest bất kỳ event nào
- ⚠️ `qr-image` endpoint trong controller có [Authorize] class-level nhưng **không có EventAccessFilter** → user đã login có thể xem QR của guest bất kỳ event nào nếu biết guestId (GUID nên khó đoán)
- ⚠️ Checkin recent/stats endpoints không verify user thuộc event đó

### IDOR/BOLA Risk: LOW-MEDIUM
- GuestId là GUID (khó brute force)
- Nhưng nếu biết GUID thì không có ownership check ở một số endpoint

---

# PHẦN 7 — SESSION / COOKIE / TOKEN AUDIT

### Cookie Configuration
```csharp
Cookie.HttpOnly = true          // ✅ JS không đọc được
Cookie.SecurePolicy = Always    // ✅ Chỉ gửi qua HTTPS
Cookie.SameSite = Strict        // ✅ Chống CSRF
Cookie.Name = "__SK_Auth"       // ✅ Custom name
```

### JWT Configuration
```csharp
ValidateIssuer = true           // ✅
ValidateAudience = true         // ✅
ValidateLifetime = true         // ✅
ValidateIssuerSigningKey = true // ✅
```

### Vấn đề
- **CRITICAL:** JWT Secret trong production appsettings.json là `"CHANGE_ME_USE_ENVIRONMENT_VARIABLE_OR_USER_SECRETS_MIN_32_CHARS!!"` — đây là placeholder, nếu dùng thì mọi JWT đều fake được
- ⚠️ JWT ExpiryMinutes=60 nhưng JwtSettings class default=480 (8h) — cần verify cái nào thắng
- ⚠️ Không có token revocation mechanism (ngoài refresh token)

---

# PHẦN 8 — INPUT VALIDATION / INJECTION AUDIT

### SQL Injection: LOW RISK
- Dùng Entity Framework Core với parameterized queries
- Không thấy raw SQL hoặc string concatenation trong queries
- ✅ An toàn

### XSS Risk: MEDIUM
- Razor views tự encode output (@Model.Property)
- ⚠️ Một số chỗ dùng `@Html.Raw()` trong Dashboard JS (serialize JSON) — cần kiểm tra
- ⚠️ CSP cho phép `'unsafe-inline'` giảm hiệu quả phòng chống XSS
- ⚠️ Scanner view inject HTML trực tiếp từ SignalR data vào DOM — dùng `esc()` function nhưng cần verify

### CSV Injection: LOW RISK
- Export Excel dùng ClosedXML (binary format, không CSV text)
- Import CSV dùng CsvHelper (parse only, không execute)

### Path Traversal: PROTECTED
- FileStorageService validate path không escape ra ngoài wwwroot/uploads
- ✅ Tốt

### QR Content Injection: PROTECTED
- QR token là HMAC-signed string, không chứa user input
- ✅ Tốt

---

# PHẦN 9 — FILE / QR / EXPORT AUDIT

### File Upload
- ✅ Extension whitelist (.xlsx, .xls, .csv)
- ✅ Size limit 10MB per import
- ✅ FileStorageService restrict upload folders
- ✅ Static file middleware block direct access to uploads (trừ backgrounds)
- ⚠️ Kestrel MaxRequestBodySize=50MB hơi lớn

### QR Security
- ✅ HMAC-SHA256 signed tokens
- ✅ Event-scoped (QR chứa eventId)
- ✅ Fixed-time comparison chống timing attack
- ✅ QR revocation support (token match check)
- ✅ Không expire (permanent, theo yêu cầu business)
- ⚠️ Old format backward compatible (5 parts) — nên deprecate sau khi migrate

### Export
- ✅ Export yêu cầu OrgMember + EventAccessFilter
- ✅ Excel binary format (không CSV injection risk)

---

# PHẦN 10 — SIGNALR / REALTIME AUDIT

### Hub Authorization
- ✅ Both hubs have `[Authorize]` class attribute
- ✅ `JoinEvent`/`JoinDashboard` validate eventId format + check access via IEventAuthorizationService

### Potential Issues
- ⚠️ Hub exception messages có thể leak info: "Access denied to event {eventId}" → nên dùng generic message
- ⚠️ Broadcast `CheckinUpdate` gửi full `CheckinResponse` có thể chứa guest info → chỉ nên gửi tóm tắt
- ⚠️ Không có rate limiting trên SignalR hub method calls

---

# PHẦN 11 — PRODUCTION / DEPLOYMENT AUDIT

### CRITICAL Issues
1. **Database password hardcode** trong 6 files appsettings — phải dùng environment variable
2. **JWT secret là placeholder** — nếu production dùng string "CHANGE_ME..." thì ai cũng forge được JWT
3. **Health endpoint `/health` public** — lộ database connectivity status
4. **Thiếu ForwardedHeaders** — scheme sai, ảnh hưởng cookie, redirect, URL generation

### Deployment Config
- App chạy qua NSSM service (non-containerized)
- Cloudflare Tunnel forward HTTP:5001
- No separate web server (Kestrel direct)
- Auto database migration on startup

### Logging
- Serilog ghi file + console
- ⚠️ Log có thể chứa IP address, username — cần redaction policy
- ✅ Không log password hay sensitive data trực tiếp

---

# PHẦN 12 — BUSINESS LOGIC ABUSE

| Scenario | Phòng chống | Đánh giá |
|----------|-------------|----------|
| Check-in nhiều lần | ✅ Single/Multiple mode + max count | Tốt |
| Bypass thời gian check-in | ✅ IsCheckinOpen() check | Tốt |
| QR event khác | ✅ EventId verification trong QR token | Tốt |
| QR giả/forge | ✅ HMAC signature verification | Tốt |
| Scan hàng loạt spam | ✅ Rate limit 10/s + debounce | Tốt |
| Sửa trạng thái trái phép | ✅ Checkin chỉ qua API có auth | Tốt |
| Export ngoài phạm vi | ✅ EventAccessFilter | Tốt |
| Xem realtime event khác | ✅ Hub authorization check | Tốt |
| Update seat event khác | ⚠️ Chỉ check Scanner role, không check event | Cần fix |

---

# PHẦN 13 — ASP.NET CORE HARDENING CHECKLIST

| Item | Trạng thái | Ghi chú |
|------|-----------|---------|
| UseForwardedHeaders | ❌ THIẾU | CRITICAL — phải thêm |
| HSTS | ✅ (Cloudflare) | App cũng có UseHsts() |
| HTTPS Redirection | ⚠️ Redirect về HTTP | Do thiếu ForwardedHeaders |
| Antiforgery | ✅ | Dùng trên login/forms |
| Cookie Policy | ✅ | HttpOnly, Secure, SameSite |
| Authorization Policies | ✅ | 4 policies rõ ràng |
| Security Headers | ⚠️ | Có nhưng thiếu vài header |
| Exception Handling | ✅ | GlobalExceptionMiddleware |
| Rate Limiting | ✅ | AspNetCoreRateLimit |
| Data Protection Keys | ⚠️ Chưa xác minh | Nên persist keys |
| Identity Lockout | ✅ | 5 attempts / 15 min |
| Request Size Limits | ⚠️ | 50MB hơi lớn |
| File Upload Limits | ✅ | 10MB per import |
| Model Validation | ✅ | FluentValidation |
| Output Encoding | ✅ | Razor auto-encode |
| CORS | ✅ | Configured |
| CSP | ⚠️ | unsafe-inline |
| Host Filtering | ⚠️ | AllowedHosts="*" |
| Secret Management | ❌ | Hardcode trong appsettings |

---

# PHẦN 14 — ƯU TIÊN SỬA LỖI

## A. Cần sửa NGAY hôm nay

1. **Thêm ForwardedHeaders middleware** — redirect đang về HTTP
2. **Chuyển DB password sang environment variable** — đang lộ trong source
3. **Set JWT secret thực sự qua environment variable** — đang là placeholder
4. **Thêm authorization cho /health endpoint**

## B. Cần sửa trong 7 ngày

5. Thêm EventAccessFilter cho `update-seat` endpoint
6. Bỏ `'unsafe-inline'` khỏi CSP script-src (dùng nonce)
7. Thêm `Permissions-Policy` header
8. Set `AllowedHosts` cụ thể thay vì `"*"`
9. Bỏ `ws:` khỏi CSP connect-src (chỉ giữ `wss:`)
10. Thêm `Cache-Control: no-store` cho authenticated responses

## C. Cần sửa trong 30 ngày

11. Implement Data Protection key persistence
12. Thêm CAPTCHA sau 3 failed login
13. Thêm absolute session expiration
14. Review SignalR hub exception messages (không leak eventId)
15. Giảm Kestrel MaxRequestBodySize xuống 20MB
16. Thêm logging redaction cho PII

## D. Nâng cấp dài hạn

17. MFA cho Admin/QuanLy
18. Audit log dashboard
19. Penetration testing chuyên nghiệp
20. Secret management (Azure Key Vault / HashiCorp Vault)

---

# PHẦN 15 — REMEDIATION PLAYBOOK

## Bước 1: ForwardedHeaders (NGAY)
**Mục tiêu:** Fix HTTPS redirect
**Lý do:** App đang redirect về HTTP, ảnh hưởng cookie security
**Rủi ro nếu không sửa:** Cookie có thể không được gửi, login loop, mixed content
**Cách làm:**

Trong Program.cs, thêm TRƯỚC `app.UseHttpsRedirection()`:
```csharp
using Microsoft.AspNetCore.HttpOverrides;
// ...
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
    KnownNetworks = { new IPNetwork(IPAddress.Any, 0) },
    KnownProxies = { }
});
```
**Verify:** `curl -sI https://checkin.gianguyen.cloud/` → Location phải là `https://...`

## Bước 2: Secret Management (NGAY)
**Mục tiêu:** Xóa credentials khỏi source code
**Cách làm:**

Trên server, set environment variables:
```bash
# Trong NSSM service hoặc system env
ConnectionStrings__DefaultConnection="Host=localhost;Port=5432;Database=sk_checkin;Username=postgres;Password=STRONG_NEW_PASSWORD"
JwtSettings__Secret="<random 64 char string>"
```

Trong appsettings.json thay bằng placeholder:
```json
"ConnectionStrings": {
    "DefaultConnection": "SET_VIA_ENVIRONMENT_VARIABLE"
}
```
**Verify:** App vẫn chạy, appsettings không còn password

## Bước 3: Health Endpoint Auth (NGAY)
**Cách làm:**
```csharp
app.MapHealthChecks("/health").RequireAuthorization("SuperAdmin");
```
**Verify:** `curl https://checkin.gianguyen.cloud/health` → 401/302

## Bước 4: EventAccessFilter cho update-seat (7 ngày)
**Cách làm:** Trong GuestsApiController.UpdateSeat(), thêm:
```csharp
var guest = await _uow.Guests.GetByIdAsync(request.GuestId);
if (guest == null) return NotFound();
// Verify caller has access to this guest's event
var hasAccess = await _eventAuthService.CanAccessEventAsync(guest.EventId);
if (!hasAccess) return Forbid();
```

## Bước 5: AllowedHosts (7 ngày)
```json
"AllowedHosts": "checkin.gianguyen.cloud;localhost"
```

---

# PHẦN 16 — BÁO CÁO CUỐI CÙNG

## Kết luận: Hệ thống CHƯA đạt mức "bảo mật chuyên nghiệp đầy đủ"

### Tổng điểm: 62/100

### Còn thiếu gì:
Hệ thống có nền tảng bảo mật **tốt** (auth, lockout, rate limit, CSRF, role-based), nhưng có **4 lỗ hổng cấu hình nghiêm trọng** cản trở production-ready:

1. **Redirect HTTPS→HTTP** do thiếu ForwardedHeaders — ảnh hưởng toàn bộ cookie/session security
2. **Credentials trong source code** — vi phạm nguyên tắc bảo mật cơ bản nhất
3. **JWT secret là placeholder** — ai đọc code đều forge được token
4. **Health endpoint public** — lộ trạng thái infrastructure

### 10 việc quan trọng nhất để tiệm cận enterprise-grade:

1. ✅→❌ Thêm `UseForwardedHeaders()` (5 phút fix, impact lớn nhất)
2. ✅→❌ Chuyển secrets sang environment variables (30 phút)
3. ✅→❌ Set JWT secret thực sự (5 phút)
4. ✅→❌ Auth cho /health endpoint (1 dòng code)
5. ⏳ EventAccessFilter cho update-seat (15 phút)
6. ⏳ Bỏ unsafe-inline trong CSP (1-2 giờ, cần nonce system)
7. ⏳ AllowedHosts cụ thể (1 phút)
8. ⏳ Permissions-Policy header (5 phút)
9. ⏳ Data Protection key persistence (30 phút)
10. ⏳ Absolute session expiration (10 phút)

### Kết luận dứt khoát:
**Sửa 4 items đầu tiên** (tổng ~40 phút) sẽ nâng hệ thống từ 62 lên **~80/100**, đủ cho production nội bộ doanh nghiệp vừa và nhỏ. Sửa thêm items 5-10 sẽ đạt **~90/100**, tiệm cận enterprise-grade.

Kiến trúc ứng dụng cơ bản lành mạnh. Vấn đề chính là **cấu hình deployment**, không phải code logic.
