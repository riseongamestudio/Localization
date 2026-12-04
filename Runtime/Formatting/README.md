# Smart và CLDR

Người viết câu đọc [hướng dẫn](../../README.md#hướng-dẫn-nhanh). Grammar là Unity Smart, không ICU. Provider dùng CustomPluralRuleProvider, pin integer cardinal CLDR 49 và culture full tag. Rule chưa hỗ trợ là lỗi.

Rule có: en/de/nl/sv/da/no/fi, vi/hi, fr/pt/pt-PT/es/it, ru/pl/ar/he và only-other ja/ko/zh/th/id/ms. Rule plural không chứng nhận renderer. V1 không có decimal/ordinal/range plural.

Nhánh theo category CLDR locale; dịch tự động đổi category rồi kiểm parser Unity. Giá IAP là string, không parse lại.
