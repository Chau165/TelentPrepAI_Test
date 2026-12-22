# Bằng chứng TDD cho kiểm tra bao phủ nguồn

## Phạm vi

Thay đổi giới hạn ở việc không coi exact/partial phrase là evidence khi chính phrase đó nằm trong ngữ cảnh phủ định tường minh. Thay đổi không tuyên bố giải quyết semantic entailment hay trích xuất toàn bộ yêu cầu học tập.

## Red → Green

1. Thêm test tái hiện câu tiếng Việt phủ định với cụm exact và kỳ vọng `MISSING`. Chạy test trước sửa, test thất bại vì nhận `PARTIAL`.
2. Sửa fixture câu để exact phrase không có dấu câu lệch, xác nhận exact path cũng bị false positive. Sau đó thêm trường hợp phủ định phía sau phrase và tiếng Anh.
3. Thêm trường hợp dương tính `không chỉ` để ngăn marker phủ định đơn giản chặn nội dung khẳng định.
4. Sửa `SourceCoverage` kiểm tra marker phủ định gần cụm match trước khi chấp nhận exact/partial. Chạy lại các test.
5. Thêm fixture JSON giáo dục đa môn gồm COVERED, PARTIAL, MISSING và phủ định tiếng Anh. Đây là fixture tổng hợp để regression test, không phải đầu ra DeepTutor thật.
6. Thêm test cho skill có objective duy nhất trùng tên. Trước sửa, test đỏ do thiếu `SKILL_OBJECTIVE_CONFLATION`; sau sửa, test xanh và trường hợp nhãn skill/objective khác nhau không bị gắn issue này.

## Lệnh và kết quả

Trước sửa, test tái hiện có kết quả đỏ đúng như kỳ vọng.

```powershell
dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --filter 'FullyQualifiedName~Explicitly_negated_requirement_is_not_reported_as_partial_coverage' --logger 'console;verbosity=minimal'
```

Sau khi rebase lên remote `main` hiện hành, nhóm test focused chạy 11 passed, 0 failed. Backend suite đầy đủ chạy 219 passed, 0 failed, 7 skipped, tổng 226. Bảy test bị skip phụ thuộc SQL Server hoặc mock/service integration chưa được bật. Suite đầy đủ có unit tests cho Interactive Builder, nhưng không có test nào dùng live DeepTutor hay end-to-end database/service.

```powershell
dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-restore --filter 'FullyQualifiedName~TPAI.Tests.SourceCoverageTests|FullyQualifiedName~Skill_that_duplicates_its_only_objective_requires_academic_review|FullyQualifiedName~Distinct_skill_and_objective_do_not_trigger_conflation_review' --logger 'console;verbosity=minimal'
dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-restore --logger 'console;verbosity=minimal'
```

Kết quả focused cuối là 11 passed, 0 failed. Kết quả full suite cuối trên baseline hiện hành là 219 passed, 0 failed, 7 skipped.

## Frontend

```powershell
npm ci --no-audit --no-fund
npm test -- --reporter=dot
npm run build
```

`npm ci` cài theo lockfile. Vitest đạt 13 test files, 127 passed. TypeScript check và Vite production build thành công, 1.935 modules transformed. npm có cảnh báo install script của `esbuild` đang chờ approval theo cấu hình, dù test và build đều hoàn tất thành công. `node_modules` và `dist` là output local bị ignore, không nằm trong commit.

## Giới hạn kiểm chứng

Coverage hiện tại vẫn dựa vào chuỗi nguyên văn/đoạn sáu từ, target parser vẫn dựa vào pattern dòng, và heuristic phủ định không phân tích cú pháp. Fixture tổng hợp kiểm tra logic regression, không đo độ bao phủ tài liệu gốc. PDF thật được dùng để kiểm tra trích xuất thủ công, không có output sinh hiện hành để tính source coverage/taxonomy precision.
