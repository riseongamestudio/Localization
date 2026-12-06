# Generator và analyzer

Người bảo trì build DLL bằng .NET SDK 8.0.408 qua `tools/build-generator.ps1`; dùng `-Check` để so byte với DLL đóng gói. Dev dùng pack không cần cài SDK.

Dev bấm Apply catalog declarations để gọi emitter thuần trong DLL bằng compiler/runtime đi kèm Unity và ghi C# ổn định. Dòng P đánh dấu input đã lưu để compiler generator không phát declarations trùng. Dev chọn thư mục output theo assembly game cần dùng keys; domain reload và build không tự sinh lại file. Người bảo trì chạy generator checks để kiểm cả chế độ chỉ có additionalfile và contract nhãn thao tác dùng chung với Runtime/Editor.
