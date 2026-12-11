# Changelog

Các thay đổi đáng chú ý dùng bố cục Keep a Changelog.

## [Unreleased]

### Fixed

- Preserve supplementary Unicode scalars through Arabic shaping, number conversion and bidi mirroring; cover emoji and ZWJ sequences in RTL and Thai TMP meshes.

- Keep TMP's logical layout in LTR mode and apply Unicode bidi order to complete .NET text elements. Mixed Latin/digit runs remain readable; Arabic bases and marks retain TMP spacing, positioning, wrapping, and alignment together.
- Exercise real TMP meshes across spacing, alignment, mixed scripts, rich text, and line wrapping; reject empty corpus captures.

### Sửa

- Sửa bidi Arabic theo UAX #9 sau khi TMP xuống dòng, giữ Arabic/Farsi Yeh theo locale và giữ Thai surrogate/grapheme cluster nguyên vẹn.
- Dịch Google miễn phí gom batch Sheets typed cells, kiểm effective cell error và giới hạn quota trước khi ghi ô đích.

## [3.1.0] - 2026-12-11

### Thêm

- `LocalizedTmpText` xử lý Arabic RTL/contextual shaping qua RTLTMPro MIT và Thai word-boundary qua zero-width space với dictionary ThaiTextCare MIT; hỗ trợ `ar` và `th` cùng 15 locale FishSort trên TMP uGUI.
- `SupportedLocale.IsRightToLeft`, `LocalizationSdk.FormatNumber` và `LocalizationSdk.FormatDate`.
- Font/fallback, CJK kinsoku và giới hạn mirror layout được ghi trong `Documentation~/Shaping.md`.

### Sửa

- CLDR provider nhận `tr`; README không còn chặn `ar`/`th`.

### Không thêm

- Thêm service `Google (free, sign in)` vào luồng Translate Empty Cells hiện có. OAuth desktop dùng PKCE + loopback, scope tối thiểu `drive.file`; tạo spreadsheet tạm, chạy GOOGLETRANSLATE, đọc kết quả và xoá file. Refresh token chỉ ở EditorPrefs máy người dùng.

## [3.0.0] - 2026-12-08

- Dev kiểm usages với native plugin dạng thư mục (Android library/framework/bundle) không còn bị báo file bị mất. Scanner chỉ bỏ qua thư mục có PluginImporter; asset Unity thiếu/hỏng vẫn chặn chứng nhận xóa.


### Thay đổi

- Dev cấu hình lịch boot theo profile của Bootstrapper 4.0.0; pack khai mặc định qua `CreateDefaults()` và giữ cấu hình nghiệp vụ riêng.
- Consumer nhận lỗi rõ khi chờ trước kích hoạt hoặc khi profile tắt step; dependency RiseOn khớp các version đã kiểm trong sandbox local.

## [2.0.1] - 2026-12-07

### Thay đổi

- Dev tích hợp cài `com.riseon.utils` tối thiểu 5.1.3 để rename trong settings (Preview/Refactor/Undo qua CodeRename) chạy tiến trình phân tích bằng GC workstation, không vượt giới hạn 60 giây ở lần chạy đầu.

- Dev cài Bootstrapper tối thiểu 3.0.1 từ registry RiseOn để dùng prefab loading hợp lệ khi import project mới.

## [2.0.0] - 2026-12-06

### Sửa

- Người bảo trì dùng cùng contract thao tác cho nút, xác nhận, Undo, validation, SDK và diagnostic ROLLOC002; generator checks kiểm chuỗi source và README, cùng CHANGELOG [Unreleased].
- Dev đọc đúng nhãn Apply catalog declarations trong diagnostic ROLLOC002, lịch sử Undo và lỗi khởi tạo SDK.
- Dev clone dự án rồi sửa declarations có thể chọn Discard mà không cần snapshot Apply catalog declarations trên máy; declarations về trạng thái lúc mở trang, bản dịch và file sinh giữ nguyên. Nút Revert declaration edits chỉ hiện khi máy có snapshot Apply catalog declarations.
- Dev chỉ xem trang đang pending có thể rời trang trực tiếp; Apply catalog declarations/Discard được hỏi khi declarations đổi trong lần mở hiện tại.

### Thay đổi

- Dev cài Utils 5.1.1, Bootstrapper 3.0.0 và Debug 3.0.0; API Localization giữ nguyên.
- Dev trên macOS dùng Apply catalog declarations để sinh keys bằng compiler/runtime đi kèm Unity; không cần cài .NET SDK cho thao tác này.
- Dev Apply catalog declarations để sinh toàn bộ typed keys với gate ODIN_INSPECTOR; khi gỡ Odin chỉ nhận diagnostic Requirements của các pack.
- Dev dùng Assets/RiseOn/Localization/Generated cho compiler input và code sinh; tự chuyển các file cùng .meta từ Assets/RiseOn/Generated và chỉnh Output trước Apply catalog declarations. Tool không tự di chuyển.
- Dev chọn Apply catalog declarations / Revert declaration edits và Apply catalog declarations/Discard khi rời trang; bản dịch và scripts đã refactor được quản lý riêng bằng Undo/source control.
- Dev mở nhóm Localization trong Debug, đọc caption theo hành động và không lặp tên pack.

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
