<p align="center">
  <img src="src/SimplePhotoManager.App/Assets/icon-256.png" width="96" alt="Biểu tượng Simple Photo Manager">
</p>

<h1 align="center">Simple Photo Manager</h1>

<p align="center">
  Nhập, xem và chỉnh ảnh trong một app desktop gọn gàng.<br>
  Windows · C# / .NET 10 · Avalonia
</p>

<p align="center">
  <a href="README.md">English</a> · <b>Tiếng Việt</b>
</p>

<p align="center"><img src="screenshots/vi/view-grid.jpg" alt="Màn Xem: cây folder bên trái, lưới ảnh bên phải"></p>

---

Simple Photo Manager làm đủ ba việc người chụp ảnh làm hằng ngày: chép ảnh từ thẻ nhớ, xem lại, và chỉnh màu đơn giản. Cả ba nằm trong một cửa sổ, và mỗi màn hình chỉ hiện đúng thứ cần cho việc đang làm.

App làm ra để dùng cá nhân, sau khi thử XnView, darktable, digiKam mà thấy hoặc lộn xộn, hoặc thiếu chức năng cho vòng việc hằng ngày này.

> **Tình trạng:** đã phát hành bản 1.0. Tải bộ cài hoặc bản zip ở trang [Releases](../../releases).

## Xem nhanh

1. **Cắm thẻ nhớ.** App tự nhận thẻ và hiện ảnh theo từng ngày. Bấm **Nhập**: từng ảnh được chép vào đúng folder và so lại với bản trên thẻ.
2. **Xem lại ảnh.** Lướt lưới ảnh, mở từng ảnh, phóng to, xem thông số chụp, đánh dấu những ảnh ưng ý.
3. **Chỉnh những ảnh đẹp.** Kéo vài thanh, cắt ảnh, hoặc áp một preset cho cả loạt. File gốc vẫn giữ nguyên.
4. **Xuất ảnh.** Chọn chất lượng và cỡ JPEG; app xuất trong lúc bạn xem tiếp.

Hình của từng bước nằm ở các mục bên dưới.

## Chức năng

### Nhập

<p align="center"><img src="screenshots/vi/import.jpg" alt="Màn Nhập: ảnh trên thẻ xếp theo ngày, folder đích ở bên trái"></p>

<table>
  <tr>
    <td width="50%"><img src="screenshots/vi/folder-template.jpg" alt="Hộp sửa mẫu folder"><br><sub>Tự ghép mẫu folder</sub></td>
    <td width="50%"><img src="screenshots/vi/import-done.jpg" alt="Kết quả nhập"><br><sub>Mọi file đã chép đều được so với thẻ</sub></td>
  </tr>
</table>

- Nhận thẻ nhớ (ổ rời có folder `DCIM`) trong khoảng 3 giây. Bấm dòng báo thẻ, rồi bấm **Nhập** là xong.
- Xếp ảnh vào folder theo mẫu tự ghép: `{camera}/{year}/{year}-{month}-{day}` ra `Sony A7C/2026/2026-12-21/`. Ô khác: `{make}`, `{type}`, `{event}`.
- Chép an toàn:
  - kiểm chỗ trống trước khi chép;
  - so từng file đã chép với bản trên thẻ, không khớp thì chép lại một lần;
  - rút thẻ, huỷ hay mất điện thì file đã xong được giữ, file dở bị xoá, và lần nhập sau chỉ chép phần còn thiếu.
- Nhớ ảnh nào đã nhập (cùng tên, dung lượng, giờ chụp) khi bản chép vẫn còn. Nội dung giống thì bỏ qua; cùng tên mà khác nội dung thì thêm `_1`, `_2`…
- Nhận JPEG, HEIC, RAW (CR2, CR3, ARW, NEF, NRW, RAF, ORF, RW2, PEF, SRW, DNG) và video. Cặp RAW+JPEG luôn đi chung.
- Nút **Tháo thẻ**: rút thẻ an toàn ngay trong app.

### Xem

<p align="center"><img src="screenshots/vi/view-photo.jpg" alt="Một ảnh đang mở, kèm bảng thông tin máy, ống kính, phơi sáng"></p>

- Duyệt folder nhanh: cây ổ đĩa, ba cỡ ảnh nhỏ, lưới giãn đều. Mục tiêu: folder 5.000 ảnh cuộn được trong dưới 2 giây trên máy tầm trung.
- Đặt được làm app xem ảnh mặc định của Windows. Double-click ảnh trong Explorer là mở thẳng ảnh đó.
- RAW hiện ảnh xem trước máy ảnh nhúng sẵn. Cặp RAW+JPEG hiện thành một ảnh.
- Hiện bản đã chỉnh của từng ảnh; file gốc không bao giờ đổi.
- Dấu Chọn, sắp theo ngày hoặc tên, phóng 10%–800%, bảng thông tin (máy, ống kính, phơi sáng, ISO…).
- Menu chuột phải: **Mở bằng…**, **Chép hình** (bản đã chỉnh), **Thông tin**.
- Ổ mạng (NAS): xem, chỉnh, xuất qua mạng; chịu được mạng chậm hay rớt mạng.

### Chỉnh

<p align="center"><img src="screenshots/vi/edit.jpg" alt="Màn Chỉnh: các thanh bên phải, preset ở dưới"></p>

<table>
  <tr>
    <td width="50%"><img src="screenshots/vi/crop.jpg" alt="Đang cắt ảnh"><br><sub>Cắt, xoay, chỉnh nghiêng</sub></td>
    <td width="50%"><img src="screenshots/vi/batch-preset.jpg" alt="Áp preset cho 20 ảnh"><br><sub>Một preset cho cả loạt đang chọn</sub></td>
  </tr>
</table>

- 10 thanh: phơi sáng, tương phản, vùng sáng, vùng tối, lạnh/ấm, xanh lá/hồng, bão hoà, phai màu, tối góc, hạt. Mỗi thanh có ô số để gõ số chính xác.
- Cắt (tự do, giữ tỉ lệ gốc, 1:1, 4:5, 3:2, 16:9, 9:16), xoay, chỉnh nghiêng ±15°.
- **Không phá ảnh gốc.** Bản chỉnh tự lưu vào một file nhỏ cạnh ảnh; dời cả folder thì bản chỉnh đi theo.
- Preset có thanh cường độ, kèm 4 preset có sẵn. Áp cho hàng trăm ảnh một lần, hoàn tác cả loạt bằng một lần bấm.
- **Lưu vào ảnh gốc** (tuỳ chọn): lần đầu, app chép bản gốc nguyên vẹn ra chỗ riêng và kiểm từng byte; **Khôi phục ảnh gốc** đưa ảnh về đúng bản đó.

### Xuất

<p align="center"><img src="screenshots/vi/export.jpg" alt="Hộp xuất ảnh: chất lượng JPEG, cạnh dài, nơi lưu, GPS"></p>

- Xuất JPEG, chọn chất lượng, cạnh dài, giữ hay bỏ GPS. Ảnh xuất ở hệ màu sRGB, giữ thông tin chụp, xoay đúng chiều.
- Xuất hàng loạt chạy nền, vẫn xem ảnh được.

### Chung

<table>
  <tr>
    <td width="50%"><img src="screenshots/vi/theme-default-dark.jpg" alt="Giao diện mặc định tối"><br><sub>Mặc định tối</sub></td>
    <td width="50%"><img src="screenshots/vi/edit-dark.jpg" alt="Màn Chỉnh ở giao diện tối"><br><sub>Chỉnh ảnh ở giao diện tối</sub></td>
  </tr>
</table>

<table>
  <tr>
    <td width="50%"><img src="screenshots/vi/theme-windows11-light.jpg" alt="Giao diện Windows 11 sáng"><br><sub>Windows 11 sáng</sub></td>
    <td width="50%"><img src="screenshots/vi/theme-windows11-dark.jpg" alt="Giao diện Windows 11 tối"><br><sub>Windows 11 tối</sub></td>
  </tr>
</table>

<p align="center"><img src="screenshots/vi/settings.jpg" alt="Màn Cài đặt"></p>

- Giao diện tiếng Việt và tiếng Anh.
- Bốn giao diện: Mặc định sáng / tối, Windows 11 sáng / tối. Cỡ chữ theo cài đặt Text size của Windows.
- Một cửa sổ, ba màn hình (Nhập, Xem, Chỉnh). Không cửa sổ nổi, không chức năng chỉ dùng được bằng phím tắt.

<sub>Ảnh trong các hình trên là ảnh mẫu CC0 từ Wikimedia Commons. Xem [danh sách nguồn](screenshots/CREDITS.md).</sub>

## Luật an toàn

Code bắt buộc theo các luật này, và có test kiểm.

| | |
|---|---|
| **Ảnh gốc không bao giờ bị sửa** | trừ khi bạn bấm *Lưu vào ảnh gốc* và xác nhận; trước đó app giữ một bản sao đã kiểm |
| **Không bao giờ ghi lên thẻ nhớ** | ở mọi màn hình, kể cả file phụ |
| **Không ghi đè file nào** | trùng tên thì thêm `_1`, `_2`… |
| **Xoá là vào Recycle Bin** | có hỏi lại; ổ không có Recycle Bin thì không cho xoá |

## Cài đặt

1. Tải `SimplePhotoManager-…-Setup.exe` ở [Releases](../../releases).
2. Chạy file. Bộ cài chỉ cài cho user hiện tại: không cần quyền admin, không cần cài .NET riêng.

Windows có thể cảnh báo bộ cài chưa ký số. Chọn *More info → Run anyway*.

Có cả bản `.zip` chạy không cần cài: giải nén rồi chạy `SimplePhotoManager.exe`.

**Yêu cầu:** Windows 11, 64-bit (Windows 10 có thể chạy nhưng chưa thử). Linux và macOS đang trong kế hoạch: code giữ phần chỉ dành cho Windows riêng trong `Platform.Windows`.

## Build từ mã nguồn

Cần [.NET SDK 10.0.405](https://dotnet.microsoft.com/download) (khoá trong `global.json`).

```bash
git clone https://github.com/Golizza/simple-photo-manager.git
cd simple-photo-manager
dotnet run --project src/SimplePhotoManager.App      # chạy app (Windows)
dotnet test                                          # chạy mọi test (Windows, Linux hay WSL)
```

Trên Linux hoặc WSL, các script trong `bin/` làm cùng các bước, và CI chạy đúng các script này:

| Script | Làm gì |
|---|---|
| `bin/setup.sh` | Khôi phục thư viện |
| `bin/test.sh` | Chạy mọi test, ghi JUnit XML vào `build/test-results/` |
| `bin/lint.sh` | Kiểm `dotnet format` (cảnh báo tính là lỗi) |
| `bin/build.sh` | Build bản Windows đã lược và zip chạy không cần cài; có `makensis` thì ra thêm `Setup.exe` (NSIS) |

## Cấu trúc code

Modular monolith + MVVM:

```
src/
  SimplePhotoManager.SharedKernel       kiểu dùng chung, interface với hệ điều hành
  SimplePhotoManager.Modules.Import     quét thẻ, mẫu folder, chép an toàn
  SimplePhotoManager.Modules.Library    folder, thông tin ảnh, dấu Chọn
  SimplePhotoManager.Modules.Editing    xử lý màu, cắt, bản chỉnh cạnh ảnh
  SimplePhotoManager.Modules.Presets    preset và cường độ
  SimplePhotoManager.Modules.Export     xuất JPEG, Lưu vào ảnh gốc
  SimplePhotoManager.Imaging            giải mã (SkiaSharp, Magick.NET) và dựng ảnh
  SimplePhotoManager.Platform.Common    file và bản thay thế chạy mọi nơi
  SimplePhotoManager.Platform.Windows   nhận thẻ, Recycle Bin, Open with, tháo thẻ
  SimplePhotoManager.Presentation       ViewModel (không dùng kiểu của giao diện)
  SimplePhotoManager.App                view Avalonia, giao diện, ghép dịch vụ
tests/                                  test xUnit v3
```

Lõi không gọi thẳng giao diện hay hệ điều hành. Thao tác file, giờ, ổ đĩa đều được truyền vào, nên test giả lập được rút thẻ, đầy ổ, file hỏng.

## Góp ý

Repo này là bản sao chỉ đọc của mã nguồn, cập nhật mỗi lần phát hành. Việc phát triển làm ở chỗ khác, nên **không nhận pull request**.

Rất hoan nghênh báo lỗi và góp ý: [mở issue](../../issues). Báo lỗi thì kèm các bước tái hiện và phiên bản app (Cài đặt → cuối trang → *Chép*).

## Giấy phép

**Mở mã nguồn, không dùng cho thương mại.** Simple Photo Manager phát hành theo [PolyForm Noncommercial License 1.0.0](LICENSE).

**Được** dùng, chép, sửa, chia sẻ cho mọi mục đích **phi thương mại**: dùng cá nhân, học tập, nghiên cứu, dự án sở thích, tổ chức từ thiện, trường học, cơ quan nhà nước.

**Không được** dùng cho thương mại nếu chưa có giấy phép riêng của tác giả, gồm:
- bán app;
- gói vào sản phẩm hay dịch vụ thu tiền;
- dùng trong doanh nghiệp để kiếm lợi thương mại.

Vì cấm thương mại, giấy phép này không phải giấy phép "open source" theo định nghĩa của OSI.

Thành phần bên thứ ba giữ giấy phép riêng: xem [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Bản quyền © 2026 Golizza.
