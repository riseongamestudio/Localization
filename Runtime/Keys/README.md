# Key có kiểu

Dev dùng [Apply catalog declarations và rename](../../README.md#kiểm-dữ-liệu), không gõ GUID. Shop/Buy sinh TextKeys.Shop.Buy; Languages và AssetKeys là root độc lập. Serialized reference giữ identity qua rename.

Args chỉ string/integer/decimal/Count. Gameplay đổi dữ liệu gọi Bind hoặc resolve lại; locale event không tự đọc object gameplay bằng reflection.
