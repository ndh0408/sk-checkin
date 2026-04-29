# Quy trình hoạt động - SK Checkin

```mermaid
flowchart TD
    SA(["SuperAdmin"]) --> B["Tạo Tổ chức"]
    B --> C["Tạo tài khoản OrgOwner"]

    C --> D(["OrgOwner đăng nhập"])
    D --> E["Tạo Sự kiện"]
    E --> F["Phân quyền nhân viên"]
    E --> G["Tạo cổng check-in"]

    F & G --> H{"Nhập khách mời"}

    H --> H1["Nhập thủ công"]
    H --> H2["Upload Excel / CSV"]

    H2 --> H3["Chọn cột tương ứng"]
    H3 --> H4{"Validate từng dòng"}
    H4 -->|"Lỗi"| H5["Báo lỗi - Bỏ qua"]
    H4 -->|"Hợp lệ"| I

    H1 --> I["Hệ thống sinh QR code cho từng khách"]

    I --> J{"Phát QR cho khách"}
    J --> J1["Gửi Email"]
    J --> J2["In giấy mời"]
    J --> J3["Gửi Zalo / Messenger"]
    J --> J4["Xuất Badge theo mẫu"]

    J1 & J2 & J3 & J4 --> K

    K(["Ngày diễn ra sự kiện"])

    K --> L["Khách xuất trình QR"]
    L --> M["Staff quét QR bằng thiết bị"]
    M --> N{"Hệ thống kiểm tra"}

    N -->|"Hợp lệ"| P["Cho vào - Hiển thị thông tin khách"]
    N -->|"Đã vào rồi"| Q["Cảnh báo - Tuỳ chính sách"]
    N -->|"Không hợp lệ"| R["Từ chối - QR sai / hết hạn"]

    P & Q & R --> S["Cập nhật Dashboard real-time"]

    S --> T["BTC theo dõi số lượng và thống kê"]

    T --> U{"Sự kiện kết thúc?"}
    U -->|"Còn tiếp"| L
    U -->|"Kết thúc"| V

    V(["Sau sự kiện"])
    V --> W["Xem báo cáo"]
    V --> X["Xuất Excel lưu trữ"]
    V --> Y["Xuất chứng chỉ / Badge"]

    Y --> Z["Chọn mẫu Template và danh sách khách"]
    Z --> AA["Hệ thống tự điền thông tin"]
    AA --> AB["Download ZIP - PNG / JPG / PDF"]
```

---

## Chi tiết từng bước

### 1. Thiết lập hệ thống (SuperAdmin)

- Tạo Tổ chức: tên, email, logo
- Tạo tài khoản OrgOwner, gắn vào tổ chức

### 2. Chuẩn bị sự kiện (OrgOwner)

- Tạo Sự kiện: tên, ngày giờ, địa điểm, thời gian check-in, sức chứa
- Phân quyền nhân viên: Admin / Operator / Staff / Viewer
- Tạo cổng check-in: Cổng chính, Cổng VIP...

### 3. Nhập danh sách khách mời

- Nhập thủ công từng khách hoặc Upload file Excel/CSV
- Hệ thống validate từng dòng, báo lỗi cụ thể
- Tự động sinh QR code có chữ ký bảo mật cho từng khách

### 4. Phát QR cho khách

- Xuất toàn bộ QR dạng file ZIP
- Hoặc xuất Badge/giấy mời theo mẫu thiết kế
- Gửi qua Email, in giấy, gửi Zalo/Messenger

### 5. Ngày sự kiện — Check-in

- Khách xuất trình QR (điện thoại hoặc giấy in)
- Staff quét QR bằng thiết bị/camera
- Hệ thống phản hồi ngay:
  - **Xanh**: hợp lệ, cho vào
  - **Vàng**: cảnh báo (đã check-in rồi)
  - **Đỏ**: từ chối (QR sai / hết hạn / bị huỷ)
- Dashboard cập nhật real-time, không cần tải lại trang

### 6. Sau sự kiện

- Xem báo cáo: đã vào / chưa vào / lịch sử check-in
- Xuất Excel để lưu trữ
- Xuất chứng chỉ/Badge: chọn mẫu, chọn khách, hệ thống tự điền thông tin, download ZIP

---

## Vai trò

| Vai trò | Làm gì |
|---|---|
| **SuperAdmin** | Tạo tổ chức, tạo tài khoản OrgOwner |
| **OrgOwner** | Tạo sự kiện, phân quyền nhân viên |
| **Operator** | Nhập khách, tạo QR, xuất báo cáo |
| **Staff** | Đứng cổng quét QR |
| **Viewer** | Chỉ xem dashboard và báo cáo |
| **Khách mời** | Nhận QR, xuất trình khi vào |
