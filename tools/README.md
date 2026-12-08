# Công cụ kiểm Unity

Người bảo trì chạy `verify-unity.ps1 -Tooling <UPM checkout> -Project <bản chép> -Output <bằng chứng>`. Tooling cần `tools/unity.py`, `riseon.unity_process` và `UnityLifetime.cs`. Mọi operation và phase Prepare gọi CLI chung; `-Graphics` dùng D3D11 trên desktop ẩn và được truyền tiếp qua Compile/CompletePrepare.

Helper giữ Licensing Client dùng chung, ghi canonical logs riêng từng invocation và receipt `<log>.process.json`; caller giữ nguyên exit 124/126. Người phát hành cập nhật pin public sau khi tooling được phát hành; không pin commit local chưa push.
