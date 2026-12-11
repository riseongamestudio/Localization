# Text shaping và xuống dòng

Tài liệu này dành cho người tích hợp pack vào game dùng TMP uGUI. Unity 6000.3 Advanced Text Generator dùng HarfBuzz, ICU và FreeType nhưng chỉ áp dụng cho UI Toolkit; TMP uGUI không tự chạy bộ máy đó. `TMP_Text.isRightToLeftText` cũng không tự tạo dạng chữ Arabic theo vị trí.

Pack 3.1.0 giữ API binding hiện tại. `LocalizedTmpText` dùng mã MIT của RTLTMPro để tạo contextual forms, nối chữ, xử lý tashkeel, rich-text marker, số và các run Latin trong câu Arabic, sau đó đặt hướng RTL cho TMP. Với Thai, pack dùng tokenizer trie và dictionary MIT của ThaiTextCare, chèn U+200B ở ranh giới từ; dấu thanh/nguyên âm vẫn do font OpenType `mark`/`mkmk` và TMP xử lý. Dictionary được tải lazy lần đầu có text Thai, nên không làm chậm locale khác.

CJK dùng font asset theo locale và fallback chain của TMP. TMP đã có `leadingCharacters`/`followingCharacters` cho line breaking CJK; người tích hợp phải cung cấp font cho đúng script (zh-Hans, zh-Hant, ja, ko), bật multi-atlas khi cần và kiểm kinsoku trên Player. Font fallback tìm nhiều asset sẽ tăng CPU lookup và draw calls, vì vậy nên đổi font asset theo locale cho CJK lớn.

Phần game phải làm:

- Mirror container, thứ tự nút, icon, swipe direction và vùng chạm khi `SupportedLocale.IsRightToLeft` là `true`; pack không thể đoán semantic layout của game.
- Chọn TMP font có glyph Arabic/Thai và GPOS mark positioning; không dùng font chỉ có codepoint nhưng thiếu OpenType tables.
- Dùng `LocalizationSdk.FormatNumber`/`FormatDate` cho số và ngày thay vì nối chuỗi invariant.
- Kiểm câu dài, rich tags, placeholder, số/Latin lẫn trong Arabic, khung hẹp Thai, và kinsoku CJK trên IL2CPP Android/iOS.

Nguồn kỹ thuật: [Unity Advanced Text Generator 6000.3](https://docs.unity3d.com/6000.3/Documentation/Manual/UIE-advanced-text-generator.html), [Unity TMP fallback fonts](https://docs.unity.cn/Packages/com.unity.ugui@2.0/manual/TextMeshPro/Settings.html), [RTLTMPro MIT](https://github.com/pnarimani/RTLTMPro), [ThaiTextCare MIT](https://github.com/phanphantz/ThaiTextCare-for-Unity), [Unicode UAX #9](https://www.unicode.org/reports/tr9/), [Unicode UAX #14](https://www.unicode.org/reports/tr14/), [Microsoft complex script shaping](https://learn.microsoft.com/en-us/globalization/reference/universal-shaping-engine).
