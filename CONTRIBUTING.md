# Đóng góp

Tác giả và reviewer đọc [luật RiseOn](https://github.com/riseongamestudio/upm/blob/569d95e8b8dc795de6541821bbb72e6682539923/CONTRIBUTING.md), kiểm sandbox và ghi thay đổi trong CHANGELOG trước khi phát hành.

Người bảo trì dùng `LocalizationApply` trong Runtime làm nguồn duy nhất cho nhãn thao tác. Generator checks dùng Roslyn để đọc literal, cả nhánh chưa compile; Markdig 0.37.0 (chỉ dependency của tests) đọc CommonMark trong mọi README và CHANGELOG [Unreleased]. Dev chạy `dotnet restore Generator~/Tests/GeneratorChecks.csproj --locked-mode` rồi `dotnet run --project Generator~/Tests/GeneratorChecks.csproj -c Release --no-restore` bằng SDK 8.0.408; không sửa lịch sử đã phát hành để làm check xanh.

Người bảo trì fetch đầy đủ lịch sử và tag (`git fetch --tags` nếu clone đã có đủ lịch sử). Generator checks đối chiếu từng mục version với tag phát hành `v<SemVer>` mới nhất có trong lịch sử HEAD, giữ nguyên từng byte sau checkout filter của Git; thêm mục version mới khi phát hành không cần cập nhật check. Repo chưa có tag phát hành sẽ in thông báo bỏ qua; CI checkout dùng `fetch-depth: 0`. Người bảo trì giữ các ca kiểm âm cho literal, constant qua nhiều file, nhánh chưa compile và cấu trúc CommonMark.
