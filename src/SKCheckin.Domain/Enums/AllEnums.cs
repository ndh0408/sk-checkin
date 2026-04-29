namespace SKCheckin.Domain.Enums;

public enum UserRole
{
    Admin = 0,      // Toàn quyền hệ thống (trước: SuperAdmin)
    QuanLy = 1,     // Quản lý: tạo SK, quản lý SK mình tạo, tạo ĐT/NV (trước: OrgOwner)
    DoiTac = 2,     // Đối tác: quản lý khách + quét QR cho SK được giao (trước: OrgMember)
    NhanVien = 3    // Nhân viên: chỉ quét QR cho SK được giao
}

public enum EventStatus
{
    Draft = 0,
    Active = 1,
    Completed = 2,
    Cancelled = 3
}

public enum CheckinStatus
{
    NotCheckedIn = 0,
    CheckedIn = 1,
    Cancelled = 2
}

public enum MappingMode
{
    LayerMapping = 0,
    PositionOverlay = 1
}

public enum ExportFormat
{
    PNG = 0,
    JPG = 1,
    PDF = 2
}

public enum ExportJobStatus
{
    Pending = 0,
    Processing = 1,
    Completed = 2,
    Failed = 3,
    Cancelled = 4
}

public enum GateStatus
{
    Active = 0,
    Inactive = 1
}

public enum DeviceStatus
{
    Online = 0,
    Offline = 1
}

public enum FieldAlignment
{
    Left = 0,
    Center = 1,
    Right = 2
}

public enum EventRole
{
    Admin = 0,
    Operator = 1,
    Staff = 2,
    Viewer = 3
}
