# Kiểm toán lỗi mục tiêu học tập DeepTutor ngày 2026-12-23

## Kết luận

Nguyên nhân trực tiếp đã được xác nhận từ phản hồi DeepTutor đã lưu và phản hồi đọc trực tiếp. Bốn chương học trong spine có `learning_objectives` là mảng rỗng. Trang `pg_2ffa3b635e` cũng có mảng rỗng. DeepTutor không cung cấp dữ liệu mục tiêu để ánh xạ sang blueprint.

Phản hồi trang có bảy khối nội dung ở trạng thái sẵn sàng và anchor nguồn hợp lệ trỏ tới Knowledge Base của nguồn. Các điều kiện đó không thay thế được mục tiêu học tập. Vì vậy bản sửa giữ nguyên nội dung, đánh dấu lỗi mục tiêu là blocker học thuật và tiếp tục chặn duyệt hoặc xuất bản cho tới khi có metadata có căn cứ.

Nguyên nhân sâu hơn khiến DeepTutor trả mảng rỗng chưa thể xác minh. PDF gốc và manifest nguồn cục bộ đang thiếu nên chưa thể đối chiếu nội dung PDF hoặc chạy lại tích hợp trên đúng nguồn.

## Dữ liệu kiểm chứng

| Phần | Bằng chứng đã quan sát |
| --- | --- |
| Tác vụ | `ae7d0067-7eca-4c44-a5cc-d15ed37ba439`, `FAILED`, giai đoạn `COMPILING_PAGES`, 0 draft unit, 0 checkpoint, blueprint revision 1 |
| Sách DeepTutor | `bk_72d992dec1` |
| Trang lỗi | `pg_2ffa3b635e` |
| Nguồn | `b7472d0e-81c4-4287-a9c5-6d5111df9845`, SHA-256 `f247bc5b729f38de98f92a26036acfbd130213b4e413afa2d8924e49460a81b2` |
| Spine thô | HTTP 200, SHA-256 `3ef825f2876bf250724fc7971060977c3ca7be2cecd3a90ed6ac2f38ddff9850`, bốn chương học có `learning_objectives: []` |
| Trang thô | HTTP 200, SHA-256 `1a3dbbab30268eeb0d324e0fee1923896397fc4c9e03d332c927456dfb437bb9`, `learning_objectives: []`, bảy khối sẵn sàng, anchor KB hợp lệ |
| Manifest tác vụ | SHA-256 `45AF385343A29B55C826A198A5DAE01A53D16735B233B96278DA8B65203D7053`, giữ nguyên trong lượt sửa này |

Fixture đã loại bỏ nội dung bài, trích đoạn nguồn, thông tin đăng nhập và đường dẫn cục bộ tại `backend/src/TPAI.Tests/Fixtures/deeptutor-objectives-incident-20261223.json`.

## Chuỗi nguyên nhân

1. DeepTutor tạo spine không có mục tiêu ở bốn chương học. Trang lỗi tiếp tục trả mảng mục tiêu rỗng.
2. `BlueprintBook.Generate` lấy spine rồi đi qua `PageTaxonomy`. Luồng cũ yêu cầu có mục tiêu trước khi dựng dòng bài, nên ném `AcademicValidationException` thay vì giữ trạng thái trường dữ liệu và trả bản nháp có lỗi kiểm định cụ thể.
3. Adapter trước đây gọi `confirm-spine` với `auto_compile=true`. Bản DeepTutor đang dùng có thể đưa tất cả trang vào hàng đợi chạy nền ngay khi xác nhận spine, trong khi xử lý blueprint còn chưa hoàn tất.
4. Bản ghi checkpoint chưa được lưu theo từng trang và ID bài được tạo ngẫu nhiên mỗi lần thử. Khi một trang lỗi, tiến độ đã tạo trước đó không thể phục hồi ổn định.

Tài liệu API của đúng commit DeepTutor đang ghim cho thấy phản hồi `confirm_proposal` chứa spine và `confirm_spine` chỉ xếp trang chạy nền khi `auto_compile` bật. [Định nghĩa API tại commit đã ghim](https://github.com/HKUDS/DeepTutor/blob/1961fbe95a16f03c9e0b79834c4b9344454e42a0/deeptutor/api/routers/book.py) và [vòng đời engine tại commit đã ghim](https://raw.githubusercontent.com/HKUDS/DeepTutor/1961fbe95a16f03c9e0b79834c4b9344454e42a0/deeptutor/book/engine.py).

## Thay đổi triển khai

- Thêm hợp đồng DeepTutor có kiểu dữ liệu, giữ trạng thái trường `Missing`, `Null`, `Empty`, `Populated` và `Malformed`, nhận diện wrapper được hỗ trợ và lưu hash phản hồi để truy nguyên.
- Ràng buộc danh tính sách, chương, trang, mục tiêu, taxonomy và anchor nguồn. Không lấy môn học, skill, mục tiêu chương hoặc trích đoạn không khớp để tự suy diễn metadata còn thiếu.
- Gửi `auto_compile=false` khi xác nhận spine. Trang được đọc và xử lý theo tiến trình kiểm soát thay vì khởi chạy toàn bộ trước khi kiểm tra.
- Biến mục tiêu chương/trang thiếu hoặc sai cấu trúc, mục tiêu không nối được, taxonomy thiếu và anchor nguồn không hợp lệ thành issue `BLOCKER` trên bản nháp. `LessonQuality`, `BlueprintApply.Commit`, điều kiện người duyệt và điều kiện xuất bản hiện có vẫn được giữ.
- Lưu checkpoint trang bền vững theo flow, người tạo, nguồn và hash, revision, sách, spine cùng ID bài ổn định. Cho phép tiếp tục trang chưa hoàn tất mà không sinh lại các trang đã lưu.
- Phân loại lỗi nhà cung cấp tạm thời riêng với lỗi học thuật. Thêm chế độ `RETRY_TRANSIENT`, `RESUME_CHECKPOINT`, `REPAIR_METADATA` và `REGENERATE_NEW_VERSION`. Sửa metadata có thể chỉ rõ generation job cũ, kể cả khi lần sinh ban đầu chưa ghi dòng bài vào flow.
- Khi sửa metadata, tải lại trang từ đúng sách hiện có. Với bài đã tồn tại, giữ nguyên body, block, citation, claim và quyết định rà soát. Chỉ cập nhật contract metadata và provenance. Nếu generation job chưa từng lưu dòng bài như sự cố gốc, tạo dòng bài từ sách hiện có sau khi xác minh nguồn. Không thay PDF, tạo sách mới hoặc tự điền mục tiêu.
- Giao diện hiển thị `quality.issues`, vô hiệu hóa duyệt khi trạng thái `BLOCKED` và có nút `Rà lại metadata từ DeepTutor` cho bài có thiếu mục tiêu. Nút gửi đúng generation job cũ.

## Bằng chứng kiểm thử

- Kiểm thử tái hiện ban đầu thất bại ở `BlueprintBook.PageTaxonomy` khi `learning_objectives` rỗng, trước khi sửa logic.
- Sau sửa, bộ backend đạt 251, bỏ qua 8 bài kiểm thử SQL tích hợp cần cấu hình riêng.
- Module ExamReadiness và toàn bộ `TPAI.Api` build thành công với 0 cảnh báo, 0 lỗi. API build ghi vào thư mục output tạm biệt lập để không chạm file đang chạy.
- Bộ frontend đạt 130 kiểm thử. Build TypeScript và Vite thành công.
- Kết quả đầy đủ và lệnh chạy được ghi trong `docs/testing/deeptutor-objectives-recovery.tdd.md`.

## Những phần chưa xác minh

- Không chạy sửa sách hoặc retry job trực tiếp trên dịch vụ DeepTutor trong lượt này.
- Không thể đối chiếu PDF gốc. Thư mục nguồn kỳ vọng `C:\Users\Surface\AppData\Local\TalentPrepAI\staging\sources\b7472d0e81c44287a9c56d5111df9845` không tồn tại, vì vậy manifest và PDF staging đều vắng mặt.
- Trạng thái trang có thể thay đổi do tác vụ nền của DeepTutor trước đây. Hash và số liệu trên mô tả phản hồi đã thu tại thời điểm kiểm tra, không đảm bảo trạng thái hiện thời.
- Không chạy kiểm thử SQL Server hoặc E2E với dịch vụ thật. Tám test SQL bị skip theo cấu hình hiện có.
- Không khởi động lại hoặc ghi đè thư mục output của API đang chạy. Tiến trình API PID 21696 giữ khóa assembly tại output hiện thời, nên API được build sang output tạm biệt lập.

## Hướng dẫn khôi phục chính xác cho tác vụ gốc

Tác vụ và sách gốc được giữ nguyên. Chưa gửi POST nào vì PDF và manifest staging đã biến mất. Sau khi khôi phục nguyên trạng hai tệp đó từ bản sao lưu có thẩm quyền, xác minh hash PDF phải khớp tuyệt đối với `f247bc5b729f38de98f92a26036acfbd130213b4e413afa2d8924e49460a81b2`. Không nạp một PDF khác vào cùng source ID.

Trước khi sửa, đọc lại flow qua `GET /api/academic/flow/103f5343-26af-4072-97d0-b6698b73e3bc` bằng token Quản lý học thuật. Tác vụ thất bại có `BlueprintRevision=1`, tương ứng revision dự kiến `0`, vì luồng cũ chỉ ghi history sau khi sinh xong. Dùng revision mới nhất trả về từ GET nếu khác `0` và xác minh flow chưa duyệt hoặc xuất bản.

Gọi đúng endpoint dưới đây với token hiện tại. Thao tác này nối lại generation job và sách cũ để đọc lại metadata.

```http
POST http://localhost:8080/api/academic/flow/103f5343-26af-4072-97d0-b6698b73e3bc/revisions
Authorization: Bearer <token_quan_ly_hoc_thuat>
Content-Type: application/json
```

```json
{
  "revision": 0,
  "sourceId": "b7472d0e-81c4-4287-a9c5-6d5111df9845",
  "target": null,
  "feedback": null,
  "lessons": null,
  "generationMode": "REPAIR_METADATA",
  "generationJobId": "ae7d0067-7eca-4c44-a5cc-d15ed37ba439"
}
```

Nếu DeepTutor vẫn trả mục tiêu rỗng, flow sẽ nhận bản nháp bị chặn với issue cụ thể và nút duyệt vẫn vô hiệu. Nếu mục tiêu có căn cứ đã xuất hiện, vẫn phải hoàn tất kiểm định taxonomy, nguồn, trích dẫn và claim theo các cổng hiện hành. Không gọi approve hoặc publish cho tới khi những cổng đó đạt.
