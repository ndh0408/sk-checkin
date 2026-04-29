# SK Check-in - Event Check-in Management System

Hệ thống quản lý check-in sự kiện chuyên nghiệp, production-ready.

## Yêu cầu

- .NET 8 SDK
- PostgreSQL 14+
- Node.js (optional, for frontend tooling)

## Cài đặt và chạy

### 1. Cấu hình Database

Tạo database PostgreSQL:
```sql
CREATE DATABASE sk_checkin;
```

Cập nhật connection string trong `src/SKCheckin.Web/appsettings.json`:
```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Port=5432;Database=sk_checkin;Username=postgres;Password=postgres"
  }
}
```

### 2. Chạy ứng dụng

```bash
cd src/SKCheckin.Web
dotnet run
```

Truy cập: http://localhost:5000

### 3. Đăng nhập mặc định

- Username: `admin`
- Password: `Admin@123`

## Kiến trúc

```
src/
├── SKCheckin.Domain          # Entities, Enums, Interfaces
├── SKCheckin.Application     # DTOs, Service Contracts, Validators
├── SKCheckin.Infrastructure  # EF Core, Repositories, Services
└── SKCheckin.Web             # MVC Controllers, Views, API, SignalR
```

## Chức năng chính

- Quản lý sự kiện (CRUD, clone, stats)
- Quản lý khách mời (Import Excel/CSV, search, filter)
- QR Code (HMAC-signed, batch generate)
- Template PSD + Photopea (nhúng editor, layer mapping)
- Export thiệp hàng loạt (PNG/JPG/PDF)
- Scanner QR (mobile camera, realtime)
- Dashboard realtime (SignalR)
- Phân quyền RBAC (SuperAdmin, EventAdmin, Operator, CheckinStaff, Viewer)

## Triển khai Windows Server

1. Cài .NET 8 Runtime
2. Cài PostgreSQL
3. Publish: `dotnet publish -c Release -o ./publish`
4. Chạy: `dotnet SKCheckin.Web.dll`
5. Cấu hình IIS hoặc dùng Windows Service
