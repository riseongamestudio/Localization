# Chọn locale

Dev dùng [SDK](../Sdk/README.md), LocaleSelection.Auto hoặc Explicit(Languages.X). Preference lưu full tag, không index. Auto không ghi ngược OS.

Negotiation thử từng preference và giữ script/region, phân biệt zh-Hans/zh-Hant. Explicit retired giữ requested selection, resolve source có reason. Malformed/native error là failure; reset preference là action riêng.
