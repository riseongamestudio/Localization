# RiseOn Localization

Dev dùng key có kiểu để lấy text, chọn ngôn ngữ và gắn font/sprite trên Unity Localization 1.5.14. Người làm nội dung khai key và sửa bảng tại **Project Settings > RiseOn > Localization**.

## Mục lục

- [Yêu cầu](#yêu-cầu)
- [Cài đặt](#cài-đặt)
- [Tổng quan](#tổng-quan)
- [Hướng dẫn nhanh](#hướng-dẫn-nhanh)
- [Thành phần](#thành-phần)
- [Kiểm dữ liệu](#kiểm-dữ-liệu)
- [Dịch và nhập xuất](#dịch-và-nhập-xuất)
- [Giới hạn nghiệm thu](#giới-hạn-nghiệm-thu)
- [Lịch sử thay đổi](#lịch-sử-thay-đổi)
- [Giấy phép](#giấy-phép)

## Yêu cầu

| Phụ thuộc | Version | Cách có | Dùng cho |
|---|---|---|---|
| Unity | 6000.3.19f1 | Unity Hub, kèm Android/iOS modules | Dev chạy baseline Editor/Player |
| Odin Inspector | Bản có license | Cài từ Asset Store | Dev bật mọi assembly chức năng RiseOn qua ODIN_INSPECTOR |
| com.unity.localization | 1.5.14 | Tự cài từ Unity Registry | Author sửa String/Asset Tables, Smart, CSV/XLIFF |
| com.unity.addressables | 2.9.1 trong graph kiểm | Dependency của Unity Localization | Dev build nội dung local trong bundle |
| com.unity.ugui | 2.0.0 | Tự cài theo package.json | Dev gắn binding Text/TMP và Image |
| com.riseon.utils | 6.0.0 | Tự cài từ registry RiseOn | Dev dùng Settings, picker và CodeRename |
| com.riseon.bootstrapper | 4.0.0 | Tự cài từ registry RiseOn | Dev chạy BootStep |
| com.riseon.debug | 3.0.1 | Tự cài từ registry RiseOn | Dev mở lệnh tools |
| com.riseon.notifications | 2.0.0 | Tùy chọn, game tự cài từ registry RiseOn | Dev dùng adapter khi có pack |

## Cài đặt

Dev cấu hình registry RiseOn và thêm Localization 3.1.0 vào manifest:

<!-- riseon:self-install -->
```json
{
  "scopedRegistries": [
    { "name": "RiseOn", "url": "https://upm.riseongamestudio.com", "scopes": ["com.riseon", "com.google.firebase", "appsflyer-unity-plugin"] },
    { "name": "OpenUPM", "url": "https://package.openupm.com", "scopes": ["com.cysharp", "com.annulusgames", "com.google"] }
  ],
  "dependencies": { "com.riseon.localization": "3.1.0" }
}
```
<!-- /riseon:self-install -->

Dev phát triển local dùng `"com.riseon.localization": "file:D:/Unity/Projects/Localization"` để trỏ đến thư mục gốc package.

Git URL là `https://github.com/riseongamestudio/Localization.git`. Cài Git/local vẫn cần registry cho dependency. Người bảo trì đọc [CONTRIBUTING](https://github.com/riseongamestudio/Localization/blob/v3.1.0/CONTRIBUTING.md).

## Tổng quan

Text nằm trong Unity Tables. Settings giữ identity GUID, schema và reference. Dev bấm Apply catalog declarations để sinh TextKeys, Languages, AssetKeys và scalar args trong assembly chứa file output; mặc định dưới Assets/RiseOn/Localization/Generated, namespace Game.Localization. Rename giữ GUID và numeric entry ID.

Bootstrapper chạy `LocalizationSdk.Boot` để nạp bảng và font/sprite hiện tại. Getter/Awake không tự init. Text đồng bộ, không I/O. Switch nạp candidate, cập nhật Unity và preference, phát Version mới rồi nhả state cũ sau observer.

Auto đọc ưu tiên app/hệ thống; explicit lưu full tag. Locale OS hợp lệ nhưng không hỗ trợ chọn source với reason. Preference hỏng, lỗi native, thiếu bản dịch hoặc lỗi tải là failure có cause. Không fallback từng key sang English.

## Hướng dẫn nhanh

1. Người author tạo settings trên trang. Bấm action tạo Unity settings còn thiếu, Apply Languages, Create Tables và Configure Localization; đọc phạm vi thay đổi trước khi bấm.
2. Thêm key/schema và text cho mọi locale enabled. Map font/sprite tường minh; các locale có thể dùng chung asset.
3. Preview renames → Refactor nếu có caller → Apply catalog declarations. Configure Native Languages và Build Localization Content trước Player build. Pipeline content Unity đang chọn có thể build cả nội dung game.
4. Dev bật/sắp thứ tự LocalizationSdk.Boot trong Bootstrapper; scene có localized UI phải phụ thuộc bước này.

Configure Native Languages khai locale cho bản build. Build xuất đúng field localeConfig trên launcher Android và CFBundleLocalizations trên iOS; field khác được giữ. Launcher có localeConfig khác bị chặn để dev xử lý quyền sở hữu, không ghi đè cấu hình game.

```csharp
var text = LocalizationSdk.Text(TextKeys.Shop.Buy,
    new ShopBuyArgs(price: storePrice));
if (text.Success) label.text = text.Value;
else HandleLocalizationError(text.Error);

var change = await LocalizationSdk.SelectLocaleAsync(
    LocaleSelection.Explicit(Languages.Vietnamese));
```

Dev dựng language picker bằng SupportedLocales và Snapshot. `SupportedLocale.IsRightToLeft` là cờ hướng chữ để game căn lề và mirror layout; pack chỉ xử lý chuỗi trên TMP. Observe giao current state ngay trên main thread và mỗi Version một lần; dispose khi consumer dừng. Pack không tạo canvas hoặc sorting order riêng.

Người viết câu dùng Unity Smart, chẳng hạn `{count:plural:{} item|{} items}`. Count là integer không âm; decimal chỉ định dạng số. Provider pin CLDR 49 và có đủ rule cho 15 locale FishSort, gồm `tr`. Game dùng `LocalizationSdk.FormatNumber` và `LocalizationSdk.FormatDate` cho giá trị hiển thị theo locale, ví dụ `FormatDate(day, "dd/MM/yyyy")`. Xem [formatting](Runtime/Formatting/README.md).

## Thành phần

| Thành phần | Cách dùng |
|---|---|
| [SDK](Runtime/Sdk/README.md) | Boot, synchronous Text, staged switch, sticky Observe |
| [Typed keys](Runtime/Keys/README.md) | Generated key hoặc picker cho prefab/SO |
| [Bindings](Runtime/Binding/README.md) | LocalizedTmpText, LocalizedLegacyText, LocalizedImage; Bind(key, args) cho dữ liệu động |
| [Catalog](Runtime/Catalog/README.md) | Bảng, mappings và quyền sở hữu |
| [Selection](Runtime/Selection/README.md) | Auto/explicit và native read-only |
| [Notifications](Runtime/Notifications/README.md) | Content source tùy chọn resolve title/body/locale cùng Version |

Binding lỗi clear text, giữ cause. Nó acquire lượt asset riêng và trả font/material/sprite gốc trước khi release lúc disable/destroy. String args trên component escape dấu góc để dữ liệu người chơi không thành rich tags. `LocalizedTmpText` tự áp dụng Arabic shaping/RTLTMPro cho `ar` và chèn zero-width space theo từ cho `th`; chuỗi trong bảng vẫn là Unicode logical. TMP cần font có Arabic/Thai OpenType glyph và GPOS mark positioning. Game vẫn phải mirror bố cục, căn lề, thứ tự nút và vùng chạm khi `IsRightToLeft` là `true`.

Author dùng mục Validation / Preview trên Project Settings để chọn key, locale, sample args tạm và pseudo preset Unity rồi bấm Preview. Reset preview xóa output/sample tạm; thao tác này không đổi SelectedLocale, preference hoặc bảng.

Dev mở nhóm Localization trong Debug để xem state/failures, chọn locale, resolve sample và pseudo UI tạm. Assembly tools chỉ có khi UNITY_EDITOR hoặc DEBUG_TOOLS. Pseudo không đổi output logical của SDK/Notifications hay preference.

## Kiểm dữ liệu

Người author xử lý SettingsIssue đầu trang trước build. Chỉnh Tables trực tiếp hoặc import dùng chung đường drift: Use table changes → Preview renames → Apply catalog declarations. Mất hoặc hỏng schema metadata cần phục hồi shared table từ source control trước Use table changes / Apply catalog declarations. Validator so metadata với schema đã Apply catalog declarations, vẫn cho phép sửa declarations chưa Apply catalog declarations; không có database text dự phòng.

Pack quản group local RiseOn Localization và entries mới của mình. Asset game đã Addressable giữ group/address. Unity/game sở hữu profiles, databases, default group, Play Mode Script và build policy. Callback/validator không sửa ngầm; Configure/Repair là action tường minh. Build chặn schema/generated code hoặc content receipt thiếu/cũ/sai target/profile.

Rename member dùng Utils CodeRename với preview và source revision. Chuyển key giữa class, đổi namespace/args type/tên args và xóa key có args type bị chặn vì Utils thiếu API semantic tương ứng để kiểm usages. Dev có snapshot Apply catalog declarations trên máy bấm Revert declaration edits để phục hồi schema đã Apply catalog declarations; script/text dùng Undo hoặc source control riêng. Khi rời trang có declarations đổi trong lần mở hiện tại và chưa Apply catalog declarations, dev chọn Apply catalog declarations hoặc Discard declaration edits. Trên clone chưa có snapshot Apply catalog declarations local, Discard phục hồi declarations lúc mở trang; chỉ xem trạng thái pending không hiện câu hỏi; cả hai không hoàn tác script và bản dịch. Xóa key còn caller hoặc reference trong prefab/variant, scene hay ScriptableObject bị chặn và liệt kê nơi đang dùng. Find usages và Delete đọc trạng thái đang sửa của mọi scene đang mở (kể cả scene mới chưa lưu), Prefab Mode và SO/subasset; scene chưa mở được kiểm từ asset đã lưu. Dev có thể tiếp tục sửa mà không phải Save để kiểm usages; các thao tác này giữ nguyên edits, dirty state và scene setup. Nếu script/type bị thiếu hoặc Unity không nạp được asset, dev phải phục hồi asset/script/type được báo rồi kiểm lại trước khi xóa. Asset nhị phân hợp lệ được kiểm qua Unity như asset text.

ROLLOC001 cảnh báo semantic API Unity Localization và Addressables reference nhận diện là own content, chỉ trong assembly tham chiếu pack. Miễn đúng assembly nội bộ/adapter; caller dùng pragma cục bộ kèm lý do cho bypass chủ động. Guard runtime phát hiện locale/settings/database/handle lệch ở event/API boundary, không poll.

## Dịch và nhập xuất

Người author bấm Open Localization Tables để dùng nguyên CSV/XLIFF Unity. Sau import kiểm issue rồi Apply catalog declarations.

Auto Translation có Microsoft mặc định, DeepL Free, Google Basic v2, Google (free, sign in) và Gemini. Với Google (free, sign in), lần đầu bấm Sign in to Google để mở OAuth desktop loopback. Pack chỉ xin scope `drive.file`, tạo một spreadsheet tạm để chạy `GOOGLETRANSLATE` theo batch, đọc kết quả rồi xoá file qua Drive API. Refresh token chỉ lưu trong EditorPrefs của máy; Sign out xoá token. Nếu Sheets/Drive trả lỗi quota hoặc HTTP, báo cáo dừng rõ ràng và không retry vô hạn. Người gửi kiểm plan/quota thật và đọc text/key/context được gửi trước xác nhận Send. Key được che, lưu EditorPrefs trên máy, có Clear Key; đây không phải kho mã hóa. Apply catalog declarations/CI/Player không dịch.

Chỉ ô trống qua kiểm token/tag/Smart được điền với Undo. Source/schema/đích đổi hoặc cancel không ghi kết quả cũ. Báo lỗi từng ô, không retry qua dịch vụ trả phí. Live provider test cần credential riêng.

## Giới hạn nghiệm thu

Người phát hành đọc [acceptance](Documentation~/Acceptance.md), kiểm native preference/resume, bundle lifecycle, native-language QA và baseline/incremental trên thiết bị Android/iOS thật trước release. 15 locale FishSort, gồm `ar` và `th`, được pack hỗ trợ trên TMP uGUI; xem [shaping](Documentation~/Shaping.md). Glyph coverage không chứng minh mọi font hoặc username.

## Lịch sử thay đổi

Xem [CHANGELOG](CHANGELOG.md).

## Profile khởi động

Dev cấu hình bật/tắt, chặn/nền, predecessor, weight, text, action lỗi và ngưỡng chậm trong **Project Settings > RiseOn > Bootstrapper**, theo từng profile. Pack chỉ khai `CreateDefaults()` và dependency bắt buộc; settings nghiệp vụ vẫn thuộc pack này.

Auto mặc định kích hoạt boot một lần từ scene đầu tiên (scene chưa gán dùng Default). Dev muốn kích hoạt chủ động tắt Auto và gọi `BootSdk.Start(BootProfiles.Gameplay)` sau khi sinh key profile tr?n trang Bootstrapper; hàm trả ngay cùng `BootRun` khi gọi lại cùng profile. Dev `await BootSdk.Completed` để chờ bước chặn hoặc gọi `WhenReady()` trên BootStep tương ứng của pack để đọc kết quả bước. Chờ trước kích hoạt hoặc bước bị tắt báo lỗi rõ; profile khác sau kích hoạt bị từ chối. Dev đọc Snapshot/Report để xem cả bước nền.

## Giấy phép

Xem [LICENSE](LICENSE.md) và [Third Party Notices](<Third Party Notices.md>). Font acceptance là dữ liệu kiểm tạm, không phân phối trong package.
