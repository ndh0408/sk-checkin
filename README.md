# SK Check-in — Event Check-in Management System

Hệ thống quản lý check-in sự kiện xây dựng trên **ASP.NET Core 8**, **EF Core** và **PostgreSQL**, hướng tới triển khai production với cấu hình nhạy cảm tách khỏi mã nguồn.

## Yêu cầu

- .NET 8 SDK / Runtime
- PostgreSQL 14+
- Redis nếu bật cache / SignalR backplane theo cấu hình triển khai
- Node.js chỉ khi cần tooling phía frontend

## Cấu hình an toàn

Không dùng mật khẩu hoặc secret thật trong file được commit. Với môi trường production, cấu hình bằng environment variables / NSSM `AppEnvironmentExtra` theo tài liệu [`SECRETS.md`](SECRETS.md).

Ví dụ connection string:

```powershell
$env:ConnectionStrings__DefaultConnection = "Host=localhost;Port=5432;Database=sk_checkin;Username=<user>;Password=<strong-password>"
$env:JwtSettings__Secret = "<random-secret>"
```

Xem thêm:

- [`SECRETS.md`](SECRETS.md) — inventory và quy trình rotate secret
- [`DEPLOY.md`](DEPLOY.md) — triển khai
- [`OPERATIONS.md`](OPERATIONS.md) — vận hành / xử lý sự cố
- [`SECURITY_AUDIT_REPORT.md`](SECURITY_AUDIT_REPORT.md) — audit bảo mật

> Repository **không công bố tài khoản/mật khẩu quản trị mặc định**. Tài khoản bootstrap cho môi trường thực phải được tạo/cấu hình bằng quy trình triển khai riêng và đổi credential trước khi đưa hệ thống ra sử dụng.

## Chạy ứng dụng

```bash
cd src/SKCheckin.Web
dotnet run
```

Địa chỉ thực tế phụ thuộc `ASPNETCORE_URLS` / profile triển khai.

## Kiến trúc

```text
src/
├── SKCheckin.Domain          # Entities, Enums, Interfaces
├── SKCheckin.Application     # DTOs, Service Contracts, Validators
├── SKCheckin.Infrastructure  # EF Core, Repositories, Services
└── SKCheckin.Web             # MVC Controllers, Views, API, SignalR
```

## Chức năng chính

- Quản lý sự kiện: CRUD, clone và thống kê
- Quản lý khách mời: import Excel/CSV, tìm kiếm, lọc
- QR Code ký HMAC và sinh hàng loạt
- Template PSD + Photopea, layer mapping và xuất thiệp
- Scanner QR trên thiết bị di động
- Dashboard realtime qua SignalR
- RBAC: SuperAdmin, EventAdmin, Operator, CheckinStaff, Viewer

## Triển khai Windows Server

Quy trình đầy đủ nằm trong [`DEPLOY.md`](DEPLOY.md). Luồng tổng quát:

1. Cài .NET 8 Runtime và PostgreSQL.
2. Thiết lập secrets qua environment / NSSM; không ghi secret vào repo.
3. Publish bản Release.
4. Chạy bằng Windows Service / NSSM hoặc reverse proxy phù hợp.
5. Kiểm tra health, log và backup theo [`OPERATIONS.md`](OPERATIONS.md).

```bash
dotnet publish -c Release -o ./publish
```

## Security note

Nếu bất kỳ credential nào từng bị commit hoặc chia sẻ nhầm, **xóa file khỏi HEAD là chưa đủ**: phải rotate credential tương ứng và kiểm tra audit log theo quy trình khẩn cấp trong [`SECRETS.md`](SECRETS.md).
