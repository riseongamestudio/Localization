# Arabic bidi và shaping

Tài liệu này dành cho dev dùng `LocalizedTmpText`. Chuỗi trong bảng luôn giữ logical order. Binding dùng RTLTMPro để tạo presentation forms, sau đó áp dụng UAX #9 trên các ký tự đã được TMP wrap thành từng dòng để đổi thứ tự mesh; số, Latin, ngoặc và dấu câu vẫn là các run riêng.

Bảng directionality và paired brackets được sinh từ Unicode UCD 17.0.0, không dùng reflection lúc chạy. Bidi hỗ trợ paragraph RTL và các isolate/embedding theo UAX #9. Game vẫn tự mirror bố cục, căn lề, thứ tự nút và vùng chạm theo `SupportedLocale.IsRightToLeft`.