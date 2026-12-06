# Đóng góp

Tác giả và reviewer đọc [luật RiseOn](https://github.com/riseongamestudio/upm/blob/8a3f71d11fda15af396d091556963d4ae51d819b/CONTRIBUTING.md), kiểm sandbox và ghi thay đổi trong CHANGELOG trước khi phát hành.

Người bảo trì dùng `LocalizationApply` trong Runtime làm nguồn duy nhất cho nhãn thao tác. Generator checks dùng Roslyn để đọc literal, cả nhánh chưa compile; Markdig 0.37.0 (chỉ dependency của tests) đọc CommonMark trong mọi README và CHANGELOG [Unreleased]. Dev chạy `dotnet restore Generator~/Tests/GeneratorChecks.csproj --locked-mode` rồi `dotnet run --project Generator~/Tests/GeneratorChecks.csproj -c Release --no-restore` bằng SDK 8.0.408; không sửa lịch sử đã phát hành để làm check xanh.

Người phát hành cập nhật hash phần lịch sử trong `Generator~/Tests/Program.cs` khi chuyển [Unreleased] thành release; hash hiện tại khóa nội dung đã phát hành. Người bảo trì giữ các ca kiểm âm cho literal, constant qua nhiều file, nhánh chưa compile và cấu trúc CommonMark.
