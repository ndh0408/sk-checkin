namespace SKCheckin.Application.Common;

/// <summary>
/// Centralized user-facing messages. Single source of truth for all Vietnamese strings in service layer.
/// </summary>
public static class Msg
{
    // Common
    public const string EventNotFound = "Không tìm thấy sự kiện.";
    public const string GuestNotFound = "Không tìm thấy khách mời.";
    public const string UserNotFound = "Không tìm thấy người dùng.";
    public const string NoPermission = "Không có quyền truy cập.";
    public const string NoManagePermission = "Không có quyền quản lý.";

    // Auth
    public const string InvalidCredentials = "Email hoặc mật khẩu không đúng.";
    public const string AccountNotActivated = "Tài khoản chưa được kích hoạt. Vui lòng kiểm tra link mời từ quản trị viên.";
    public const string AccountDeactivated = "Tài khoản đã bị vô hiệu hóa.";
    public const string PasswordMismatch = "Mật khẩu xác nhận không khớp.";
    public const string CurrentPasswordWrong = "Mật khẩu hiện tại không đúng.";
    public const string InvalidOrExpiredLink = "Liên kết không hợp lệ hoặc đã hết hạn.";
    public const string LinkExpired = "Liên kết đã hết hạn. Vui lòng liên hệ quản trị viên để gửi lại.";
    public const string TokenUsed = "Token đã được sử dụng. Vui lòng đăng nhập lại.";
    public const string ForgotPasswordResponse = "Nếu email tồn tại, bạn sẽ nhận được link đặt lại mật khẩu.";

    // Guest
    public const string SlotCountMinimum = "Số vé phải lớn hơn hoặc bằng 1.";
    public const string CompanionCountNegative = "Số người đi kèm không được âm.";
    public const string EventClosedForGuests = "Không thể thêm khách vào sự kiện đã kết thúc hoặc đã hủy.";
    public const string SlotChangeAfterCheckin = "Không thể thay đổi số vé khi khách đã check-in.";
    public const string CheckinNotOpen = "Check-in chưa mở hoặc đã đóng!";

    // Checkin
    public const string InvalidQr = "QR code không hợp lệ!";
    public const string QrWrongEvent = "QR không thuộc sự kiện này!";
    public const string QrNotGenerated = "QR code chưa được tạo cho khách mời này!";
    public const string QrRevoked = "QR code đã bị thu hồi!";
    public const string GuestCancelled = "Khách mời đã bị hủy!";
    public const string CheckinSuccess = "Check-in thành công!";
    public const string ManualCheckinSuccess = "Check-in thủ công thành công!";
    public const string NotCheckedIn = "Khách chưa check-in.";

    // User management
    public const string EmailExists = "Email đã tồn tại trong hệ thống.";
    public const string NoRolePermission = "Bạn không có quyền gán vai trò này.";
    public const string NoEditAdmin = "Bạn không có quyền chỉnh sửa tài khoản quản trị viên.";
    public const string NoCreateRolePermission = "Bạn không có quyền tạo tài khoản với vai trò này.";
    public const string NoAssignAdminEventRole = "Không thể gán quyền Admin cho sự kiện.";

    // Bulk
    public const string NoBulkSelection = "Chưa chọn khách mời nào.";

    // Event
    public const string CannotDeleteActive = "Không thể xóa sự kiện đang diễn ra. Hãy chuyển trạng thái sang Cancelled trước.";
    public const string CannotDeleteCompleted = "Không thể xóa sự kiện đã hoàn thành.";
}
