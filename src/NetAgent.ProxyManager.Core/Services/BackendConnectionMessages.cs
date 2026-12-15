using NetAgent.ProxyManager.Core.Models;

namespace NetAgent.ProxyManager.Core.Services;

public static class BackendConnectionMessages
{
    public const string ShortMessage = "Không kết nối được máy chủ. Vui lòng kiểm tra mạng rồi thử lại.";

    /// <summary>
    /// Says what is wrong and what the user can do about it, for someone who does not know what DNS
    /// or TLS is. The technical line at the end is for the support team to read off a screenshot.
    /// </summary>
    public static string Describe(BackendConnectionDiagnosis diagnosis)
    {
        ArgumentNullException.ThrowIfNull(diagnosis);

        var advice = diagnosis.Stage switch
        {
            BackendConnectionStage.DnsFailed =>
                "Máy tính không tìm được địa chỉ của máy chủ (lỗi DNS).\n\n" +
                "Cách xử lý:\n" +
                "1. Kiểm tra máy còn vào mạng được không.\n" +
                "2. Đổi DNS của máy sang 8.8.8.8 hoặc 1.1.1.1.\n" +
                "3. Thử mạng khác, ví dụ phát 4G từ điện thoại.",
            BackendConnectionStage.ConnectBlocked =>
                "Mạng của máy đang chặn kết nối tới máy chủ.\n\n" +
                "Cách xử lý:\n" +
                "1. Nếu đang bật proxy hoặc VPN, hãy tạm dừng rồi thử lại.\n" +
                "2. Tạm tắt tường lửa hoặc phần mềm diệt virus.\n" +
                "3. Thử mạng khác, ví dụ phát 4G từ điện thoại.",
            BackendConnectionStage.TlsBlocked =>
                "Kết nối bảo mật tới máy chủ bị chặn giữa chừng. Nguyên nhân thường gặp là phần mềm " +
                "diệt virus hoặc tường lửa đang quét kết nối HTTPS, hoặc ngày giờ của máy bị sai.\n\n" +
                "Cách xử lý:\n" +
                "1. Kiểm tra ngày giờ của máy tính.\n" +
                "2. Tạm tắt phần mềm diệt virus hoặc thêm ứng dụng này vào danh sách cho phép.\n" +
                "3. Thử mạng khác, ví dụ phát 4G từ điện thoại.",
            _ =>
                "Máy tính vẫn kết nối được tới máy chủ nhưng máy chủ phản hồi chậm.\n\n" +
                "Vui lòng thử lại sau ít phút."
        };

        return $"{advice}\n\nNếu vẫn lỗi, hãy chụp màn hình thông báo này gửi cho bộ phận hỗ trợ.\n" +
               $"[{diagnosis.Stage}] {diagnosis.Host} {diagnosis.Addresses} {diagnosis.Detail}".TrimEnd();
    }
}
