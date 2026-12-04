# Binding text và asset

Dev gắn [component](../../README.md#thành-phần), chọn key/font qua picker và sync args. Gameplay đổi args gọi Bind; scene chờ Boot.

Binding giữ subscription và asset lease riêng; disable/destroy trả reference gốc trước release, enable nhận current. Không gắn raw Unity localizer cùng property.

Lỗi clear text và lưu LastError, không echo key/English. Binding không thay layout. Logical Unicode dùng cho SDK/Notifications; pseudo chỉ trình bày UI tools.
