# Nội dung Notifications

Dev cài Notifications tùy chọn rồi chọn content source Localized trong cấu hình notification. Assembly adapter gate theo package có mặt; không có hard dependency. Xem [hướng dẫn chính](../../README.md).

Dev chọn title/body bằng picker rồi khai Title Arguments và Body Arguments theo schema của từng key: tên, String / Integer / Decimal / Count và giá trị sẵn cho plan. Decimal nhập theo invariant culture (ví dụ `1.25`); Count không âm. Validator đọc content source trong notification definition và chặn key/args sai, ô trống hoặc rich text ở mọi locale enabled trước build.

Resolve đồng bộ cùng committed Version, không I/O; String giữ logical Unicode cho notification native. Chưa ready/missing/format/args hoặc output không plain/nonempty trả InvalidContent qua exception giữ cause. Notifications sở hữu thời điểm dựng plan; dữ liệu trong adapter là scalar khai trước, không đợi nguồn bất đồng bộ.

Notifications giữ schedule, variants, quyền OS và payload đã submit. Đổi locale không tự đổi payload đã submit.
