# Changelog

Các thay đổi đáng chú ý dùng bố cục Keep a Changelog.

## [Unreleased]

## [1.0.0] - 2026-12-04

### Phát hành

- Dev cài Utils 4.1.0, Bootstrapper 1.0.0 và Debug 1.0.0 từ registry RiseOn, không cần đường dẫn dependency local.

### Thêm

- Khai key/text/font/sprite trong Project Settings, sinh typed keys/scalar args bằng Apply; rename member có preview và refactor semantic qua Utils.
- Boot qua Bootstrapper, resolve đồng bộ, Auto/explicit, đổi locale có commit/version và sticky observer.
- Binding TMP, legacy Text và Image giữ lượt Addressables riêng theo consumer.
- Provider integer cardinal CLDR 49, dịch ô trống Editor và entry point CSV/XLIFF Unity.
- Setup tường minh, kiểm drift/content build, native languages, analyzer và Debug tools.
- Adapter Notifications tùy chọn; test generator/EditMode/PlayMode và probe Player.

### Sửa

- Catalog chỉ có text sau khi xóa asset cuối giữ Boot/Text/switch hợp lệ; không load/release asset table không thuộc state đó.
- Tìm usages và chặn Delete từ cùng đồ thị authoring Unity: scene đang mở/chưa lưu, Prefab Mode, prefab/variant, scene chưa mở và SO/subasset; không thay edits trong bộ nhớ bằng bản trên đĩa. Kiểu CLR thật loại reference giả trùng tên; Unity đọc cả text/binary và subasset ngoài đuôi .asset. Scan lỗi giữ path/cause và chặn trước ghi.
- Lỗi Smart trở thành issue có key/locale, font legacy có mapping được kiểm corpus, schema metadata đã Apply phải phục hồi tường minh khi hỏng/mất.
- Notifications có scalar args cho title/body và kiểm definition; Settings có locale/key/sample/pseudo preview chỉ đọc.
- Recipe Prepare tự import TMP Resources trước lượt Unity dựng fixture, reload font assets và Apply Debug trong bản kiểm.

### Giới hạn

- Rename chuyển class/namespace/args bị chặn tới khi Utils có API semantic tương ứng; không sinh alias.
- Shipping locale cần shaping và kiểm thiết bị/native/performance là gate phát hành, không suy từ compile Editor.
