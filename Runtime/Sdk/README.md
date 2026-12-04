# SDK và vòng đời

Dev đọc [hướng dẫn chính](../../README.md) để cấu hình Boot và dùng result. API chạy trên Unity main thread. Trước Boot không tải ngầm; failure giữ code/cause, chỉ đọc Value khi Success.

Observe giao current Version ngay và mỗi Version một lần; dispose khi dừng consumer. Busy giữ committed text. Lỗi tải/lưu giữ state cũ khi restore được; restore fail chuyển InvalidState. Recovery qua Boot/restart.

State acquire lượt table/cache Unity; binding acquire thêm asset operation trước gán. Candidate lỗi nhả partial loads, state cũ nhả sau observer. Không ReleaseAllTables của game.
