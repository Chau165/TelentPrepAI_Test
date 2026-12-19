# Kiểm chứng DeepTutor · mã e77c3109 · tích hợp bc4018dd

Mã được kiểm thử trên checkout chính sau fast-forward. GitHub Actions run 50492192425 trên SHA 6780c995949e87d8c98e9f85ce73dc56830d2379 đạt cả hai job. HEAD của lần chạy là bc4018dd81283fb5abaa26419e0f694125179b62; commit này chỉ bổ sung bốn báo cáo sau mã e77c3109c41dbcc0ad1c4bfa5e1246278acd10b8. Nhánh chính cục bộ codex/deeptutor-page-recovery bắt đầu tại 19b9a6bb6e47d0b6604d8fc706c4a60f785434c6. Base GitHub main 676b5153ee2827b25b4e94f6c4c4b18dcbb7a864 không đổi. PR review hiện có [#5](https://github.com/Chau165/TelentPrepAI_Test/pull/5).

Máy kiểm thử Windows · .NET SDK 9.0.321 / net8.0 · Node 26.7.0 · npm 11.17.0 · Vitest 4.1.12 · Vite 6.4.6. CI dùng Node 22 và .NET 8. Giờ ghi nhận là thời điểm ghi tệp cục bộ, UTC+7. Thư mục lệnh npm là frontend, lệnh Python là vendor/deeptutor. Dấu … trong lệnh test là `backend/src/TPAI.Tests -c Release --no-restore`. Bộ lọc ký hiệu viết gọn, dùng tiền tố `FullyQualifiedName~` cho từng tên và đặt toàn bộ bộ lọc trong dấu nháy. Kết quả nhóm chồng nhau, không cộng số lượng giữa các dòng.

| Lớp | Mốc | Lệnh | Kết quả | Đạt/lỗi/bỏ qua | Giây | Ghi chú |
|---|---|---|---|---|---|---|
| BASE | 2026-12-19T18:36:02+07:00 | `dotnet restore backend/TalentPrepAI.sln` | PASS | —/0/0 | — |  |
| BASE | 2026-12-19T18:36:50+07:00 | `dotnet build backend/TalentPrepAI.sln -c Release --no-restore` | PASS | —/0/0 | — |  |
| BASE | 2026-12-19T18:37:09+07:00 | `dotnet test backend/TalentPrepAI.sln -c Release --no-build --verbosity normal` | PASS | 107/0/4 | 14.5022 | SQL chưa bật |
| BASE | 2026-12-19T18:36:52+07:00 | `npm ci` | PASS | —/0/0 | — |  |
| BASE | 2026-12-19T18:37:14+07:00 | `npm test` | PASS | 37/0/0 | 18.91 | Không tái hiện timeout ở base |
| BASE | 2026-12-19T18:37:26+07:00 | `npm run build` | PASS | —/0/0 | — | 897,78 kB / gzip 263,46 |
| UNIT | 2026-12-19T18:38:36+07:00 | `dotnet test … --filter 'FullyQualifiedName~GenerationJobDraftsTests&#124;FullyQualifiedName~LessonQualityTests'` | FAIL | 42/9/0 | 0.285 | Trước sửa. Có hai fixture được hiệu chỉnh sau đó, xem dưới. |
| INTEGRATION | 2026-12-19T18:44:28+07:00 | `dotnet test … --filter 'FullyQualifiedName~ManagerRoutes&#124;FullyQualifiedName~ReplayIsScoped'` | PASS | 2/0/0 | 7 |  |
| INTEGRATION | 2026-12-19T18:43:39+07:00 | `dotnet test … --filter 'Category=SqlServerCrud'` | FAIL | 3/1/0 | 11 | Job classic trả 2 bài thay vì 1 |
| INTEGRATION | 2026-12-19T18:46:32+07:00 | `dotnet test … --filter 'FullyQualifiedName~GenerationJobDraftsTests&#124;FullyQualifiedName~ManagerRoutes&#124;FullyQualifiedName~NativeDeepTutor&#124;FullyQualifiedName~BlueprintCitationSyncTests'` | BLOCKED | —/0/0 | — | Lượt bị gián đoạn, có lỗi fixture, không dùng làm bằng chứng đạt. |
| UNIT | 2026-12-19T19:06:58+07:00 | `dotnet test … --filter 'FullyQualifiedName~GenerationJobDraftsTests&#124;FullyQualifiedName~ChartContract&#124;FullyQualifiedName~ManagerRoutes'` | FAIL | 19/5/0 | 8 | 5 ca ChartContract đỏ, gồm hai XY và ba cấu hình nguy hiểm. |
| UNIT | 2026-12-19T19:06:33+07:00 | `npm test -- --maxWorkers=1 src/components/LessonPreview.test.tsx src/features/ai-studio/AiStudioPage.test.tsx` | FAIL | 24/7/0 | 9.75 | Trước sửa trình đọc và biểu đồ |
| INTEGRATION | 2026-12-19T19:07:53+07:00 | `dotnet test … --filter 'Category=SqlServerCrud&#124;FullyQualifiedName~GenerationJobDraftsTests&#124;FullyQualifiedName~AmbiguousEdit&#124;FullyQualifiedName~BlockEditAndReview'` | PASS | 19/0/0 | 6 |  |
| UNIT | 2026-12-19T19:08:53+07:00 | `dotnet test … --filter 'FullyQualifiedName~LessonQualityTests&#124;FullyQualifiedName~GenerationJobDraftsTests&#124;FullyQualifiedName~NativeDeepTutorTests&#124;FullyQualifiedName~PageRecoveryTests'` | PASS | 84/0/0 | 8 |  |
| UNIT | 2026-12-19T19:09:44+07:00 | `npm test -- --maxWorkers=1 src/components/LessonPreview.test.tsx src/features/ai-studio/AiStudioPage.test.tsx` | PASS | 31/0/0 | 7.96 |  |
| UNIT | 2026-12-19T19:11:01+07:00 | `npm test -- src/App.test.tsx -t cache` | FAIL | 0/1/10 | 18.69 | Phiên hết hạn dùng lại cache |
| UNIT | 2026-12-19T19:12:45+07:00 | `npm test` | PASS | 54/0/0 | 31.34 | 2 worker, trước tách ReviewPage |
| UNIT | 2026-12-19T19:16:11+07:00 | `npm test` | FAIL | 52/2/0 | 55.25 | 2 worker, chờ heading/option |
| UNIT | 2026-12-19T19:18:14+07:00 | `npm test` | PASS | 54/0/0 | 95.83 | 1 worker, lần 1 |
| UNIT | 2026-12-19T19:19:29+07:00 | `npm test` | PASS | 54/0/0 | 72.31 | 1 worker, lần 2 |
| UNIT | 2026-12-19T19:20:45+07:00 | `npm test` | PASS | 54/0/0 | 73.82 | 1 worker, lần 3 |
| BUILD | 2026-12-19T19:14:55+07:00 | `npm run build` | PASS | —/0/0 | — | tsc -b, Vite 351,81 kB / gzip 104,16 |
| UNIT | 2026-12-19T18:42:24+07:00 | `python -m pytest -q -p no:cacheprovider tests/book/test_compile_scheduling.py tests/book/test_code_block_validation.py` | BLOCKED | —/0/0 | — | Thiếu loguru, 2 lỗi collection |
| UNIT | 2026-12-19T18:42:49+07:00 | `python -m pytest -q -p no:cacheprovider tests/book/test_compile_scheduling.py tests/book/test_code_block_validation.py` | BLOCKED | —/0/0 | — | Thiếu plugin cho asyncio_default_fixture_loop_scope |
| UNIT | 2026-12-19T18:43:52+07:00 | `python -m pytest -q -p no:cacheprovider tests/book/test_compile_scheduling.py tests/book/test_code_block_validation.py` | PASS | 30/0/0 | 3.25 | PYTHONPATH riêng, DEEPTUTOR_HOME tạm |
| INTEGRATION | 2026-12-19T19:22:06+07:00 | `dotnet test … --filter 'FullyQualifiedName~SqlHttpMockBook&#124;FullyQualifiedName~NativeDeepTutorTests'` | PASS | 7/0/0 | 11 |  |
| INTEGRATION | 2026-12-19T19:22:38+07:00 | `dotnet test backend/src/TPAI.Tests -c Release --no-build --filter 'FullyQualifiedName~ManagerRoutes'` | FAIL | 0/1/0 | 24 | Hai chủ, cùng chương trình. Trả 2 bài thay vì 1. |
| INTEGRATION | 2026-12-19T19:23:53+07:00 | `dotnet test … --filter 'FullyQualifiedName~ManagerRoutes&#124;FullyQualifiedName~SqlHttpMockBook'` | PASS | 2/0/0 | 29 |  |
| BUILD | 2026-12-19T19:24:35+07:00 | `dotnet restore backend/TalentPrepAI.sln --disable-parallel` | PASS | —/0/0 | — |  |
| BUILD | 2026-12-19T19:24:53+07:00 | `dotnet build backend/TalentPrepAI.sln -c Release --no-restore -m:1` | PASS | —/0/0 | — |  |
| INTEGRATION | 2026-12-19T19:26:24+07:00 | `dotnet test backend/TalentPrepAI.sln -c Release --no-build --verbosity normal -m:1` | PASS | 139/0/0 | 87.29 | Toàn bộ backend, bật CRUD và ReadOnly trên 2 catalog QA |
| BROWSER | 2026-12-19T19:26:39+07:00 | `node P:/tpai-qa-p0p2/browser.cjs` | PASS | 4/0/0 | — | 3 màn hình và 404, API mô phỏng |
| LIVE_E2E | 2026-12-19T18:42:31+07:00 | `Probe .NET dùng AddExamReadinessModule, GetKnowledgeHealthAsync, GetBooksHealthAsync, CheckAsync, GetIndexingReadinessAsync` | BLOCKED | —/0/0 | — | Chỉ tiền kiểm, không ghi lên dịch vụ. |
| GIT | — | `git diff --check 676b5153ee2827b25b4e94f6c4c4b18dcbb7a864 HEAD` | PASS | —/0/0 | — | Không có lỗi khoảng trắng |
| CI | — | GitHub Actions run 50492192425 trên SHA 6780c995949e87d8c98e9f85ce73dc56830d2379 | PASS | 2/0/0 | — | Backend Build & Test và Frontend Build đều success. https://github.com/Chau165/TelentPrepAI_Test/actions/runs/50492192425 |
| PRIMARY · BUILD | 2026-12-19T20:06:18+07:00 | dotnet restore backend/TalentPrepAI.sln --disable-parallel | PASS | —/0/0 | — | Checkout chính tại bc4018dd81283fb5abaa26419e0f694125179b62. |
| PRIMARY · BUILD | 2026-12-19T20:06:50+07:00 | dotnet build backend/TalentPrepAI.sln -c Release --no-restore -m:1 | PASS | —/0/0 | 31.23 | 0 cảnh báo, 0 lỗi. |
| PRIMARY · INTEGRATION | 2026-12-19T20:07:17+07:00 | dotnet test backend/TalentPrepAI.sln -c Release --no-build --verbosity normal -m:1 | PASS | 139/0/0 | 25.98 | SQL CRUD và ReadOnly trên hai LocalDB QA mới, DeepTutor ghi qua mock. Log P:/tpai-qa-p0p2/integrated-tests. |
| PRIMARY · UNIT | 2026-12-19T20:08:27+07:00 | npm test | PASS | 54/0/0 | 41.60 | 6 tệp test, chạy trong frontend. |
| PRIMARY · BUILD | 2026-12-19T20:08:45+07:00 | npm run build | PASS | —/0/0 | 8.45 | Entry JS 351,81 kB, gzip 104,16 kB. |
| PRIMARY · BROWSER | 2026-12-19T20:08:56+07:00 | node P:/tpai-qa-p0p2/browser.cjs | PASS | 4/0/0 | — | Chromium/Playwright trên frontend/dist, API tổng hợp. Job, Curriculum, Blueprint và 404. |

## UNIT · Chẩn đoán

- Lượt đầu có 9 ca đỏ gồm 3 trường hợp lệch sách/trang, 2 trường hợp neo mơ hồ, replay, nén, trạng thái và lỗi lịch sử. Trong quá trình chạy lại đã sửa fixture truyền nhầm EditedText vào Error và đặt COMPLETED cho test lịch sử vốn ngầm dùng QUEUED. Bằng chứng nén cuối so sánh toàn bộ JSON với bản đọc chuẩn, ba revision, cùng tham chiếu, đoạn sửa, neo, quyết định cũ và lỗi vượt biên.
- 15 ca ChartContract đối chiếu trực tiếp với 15 đầu vào phía UI, gồm scatter nhiều dãy, XY, bar, mixed, NaN, vô cực, script và prototype. Kiểm thêm x không tăng đều và không sắp xếp. VISUAL vẫn yêu cầu người kiểm.
- PageRecoveryTests kiểm hủy, deadline, sách tạm dừng, retry cùng job, không POST lặp và lỗi HTTP. NativeDeepTutorTests dùng HttpMessageHandler. Python dùng thư viện sẵn có của venv theo đường dẫn đọc, cài pytest và plugin ở thư mục tạm. Chỉ hai tệp vendor được chạy.
- Không xác định chắc nguyên nhân mọi timeout lịch sử. Tái hiện cache phiên cũ và hai lỗi chờ DOM khi có import lạnh. Mỗi lần mount có QueryClient riêng, chờ dữ liệu theo trạng thái và tách nạp Question/Review khỏi kiểm thử đăng nhập. Dữ liệu dài dùng change, giữ kiểm tra bàn phím riêng. Không tăng timeout. Một worker đổi thời lượng lấy ít cạnh tranh khi chạy jsdom.

## INTEGRATION · SQL Server thật, DeepTutor giả lập

- Người dùng duyệt LocalDB mới và giới hạn ghi DeepTutor qua mock. DB CRUD `TPAI_Stab_f7e4b5613d93_Test`. DB rỗng kiểm tra ApplicationIntent=ReadOnly `TPAI_Read_c6bb6dbe5048_Test`. Hai DB giữ tại máy, không dùng lại DB phát triển. Không thay đổi cấu hình, dịch vụ, KB hay staging gốc.
- Cài baseline riêng từ `01_TalentPrepAI_SQLServer_3NF_Fresh_Schema.sql`, SHA-256 `b1101072f6a1d8db4a3e442e6604dc89154eb4674716a3b8fcb51e27311a34b6`. Tạo catalog mới tên ngẫu nhiên, kết nối trực tiếp, chỉ dùng phần DDL sau USE, không chạy lệnh tạo/chuyển DB của tệp. sqlcmd ban đầu vướng đường dẫn rồi QUOTED_IDENTIFIER. Xác nhận 58 bảng, chưa có chỉ mục tùy chỉnh trước khi tiếp tục từ phần E với -I. Đủ 7 vai trò. Chạy DatabaseMigrator.Migrate áp dụng DbUp SQL Server 003/004/005, xác nhận 3 dòng journal, 129 FK và 261 chỉ mục unique gồm khóa chính. Không dùng script PostgreSQL. Baseline 58 bảng là tệp ngoài repo, cần bản được phê duyệt khi tái lập.
- Lệnh test tích hợp dùng TPAI_RUN_SQLSERVER_CRUD=1 và TPAI_TEST_SQLSERVER_CRUD_CONNECTION_STRING trỏ LocalDB mới đã có schema. Bật TPAI_RUN_SQLSERVER_READONLY=1 và TPAI_TEST_SQLSERVER_READONLY_CONNECTION_STRING chỉ cho catalog trống, Integrated Security và ApplicationIntent=ReadOnly. Không in chuỗi kết nối. Dùng thư mục staging tạm riêng từng test. Đặt các cờ trong tiến trình QA.
- Số dòng ở DB CRUD theo thứ tự users / academic_flows / curriculum_versions / lesson_contents / audit_logs. Sau migration 0/0/0/0/0. Trước lần chạy đủ 17/0/1/0/50. Sau lần chạy đủ 23/0/1/0/73. Các lượt thử và lần gián đoạn có thể để lại dữ liệu QA. Audit append-only, không xóa để ép số đếm về 0.
- SqlHttpMockBookFromStageToPublishedAndOriginalJob dựng trường/quy chế/kỳ thi bằng fixture SQL, quản lý đăng nhập qua bearer test. Tạo môn qua HTTP, stage PDF trước taxonomy, index hai lần chỉ một upload, proposal/spine/page mô phỏng, tạo bài hai khối, xác nhận hash, sửa khối, mất quyết định cũ, rà soát mới và gửi POST duyệt/xuất bản riêng. Mở lại curriculum và job, khẳng định APPROVED có thay đổi và DRAFT lịch sử giữ nguyên, cùng định danh và hash. Quyết định nguồn mẫu là ACCEPTED_UNRESOLVED. Không có thao tác phê duyệt nào trên hệ thống thật.
- MathSample là PDF một trang tự viết, Toán 9, không có dữ liệu cá nhân. SHA-256 `e51a42bba0a222527e0398bffaf9d3d67855a7dbed32466a4bf4d9870a015cc2`. Mã giả lập `bk_a`, `pg_a`, GUID job ngẫu nhiên được đối chiếu trực tiếp. Không xác nhận tính đúng của sinh nội dung từ PDF thật.
- Hai chủ A/B thử list, đoán GUID, PATCH, dùng chung khóa, trùng ID flow/curriculum và hai môn chung chương trình. Các bài kiểm SQL khác kiểm stale revision, bất biến sau duyệt/xuất, đồng bộ nhiều môn và rollback khi sai định danh. Không thử tải nhiều máy chủ.

## BROWSER · Chromium 159.0.8154.6

Playwright chạy bản dist, chặn mạng bằng route.fulfill với dữ liệu tổng hợp. Truy cập /academic, /academic/curricula/curr, /academic/ai-studio/jobs/job. Mở hồ sơ và rà soát ở Blueprint. Kiểm 3 điểm cx=60/320/580, Enter trên summary, bảng −2 → 4, ẩn body thay thế, không cho sửa, nhãn lịch sử của job PARTIAL khi flowPublished, 404 không hiển thị bài. Đây là kiểm thử giao diện tách khỏi bài SQL. Chứng cứ cục bộ `P:/tpai-qa-p0p2/browser.cjs`, `browser-output`, `job.png`, `blueprint.png`, `curriculum.png`. Vùng cuộn có thể cắt ảnh. Không đẩy log thô hay ảnh dữ liệu riêng tư.

| Build | JS đầu kB | gzip kB | Tải thêm khi mở bài |
|---|---:|---:|---|
| Base | 897,78 | 263,46 | một JS |
| Trước tách | 898,79 | 264,09 | một JS |
| Tách lần đầu | 633,48 | 188,15 | ReviewPage vẫn kéo QuestionsPage |
| Cuối | 351,81 | 104,16 | KaTeX 261,07 và LessonPreview 184,27 dùng chung |

Chín chunk JS cuối. Chromium quan sát 4 yêu cầu JS cho Blueprint, 5 cho AI Studio hoặc Curriculum. Chunk trang lần lượt 37,96 / 26,46 / 18,49 kB. Đã hết cảnh báo 500 kB. Trang đọc vẫn tải gần đủ dung lượng ban đầu. Không đo thời gian mạng thực hay xác nhận hiệu năng trên thiết bị yếu.

## LIVE_E2E = BLOCKED

- Chỉ được phép ghi DeepTutor qua mock. Không có cấu hình QA được phép ghi thật trong phạm vi đã duyệt.
- Adapter cấu hình cục bộ không nhận được HTTP cho Knowledge / Books, embedding trả HttpRequestException. 9Router configured/reachable/comboAdvertised đều true, chưa chạy suy luận.

Để nghiệm thu, chủ dự án cần cấp môi trường DeepTutor/LLM/embedding QA được phép ghi và baseline SQL riêng. Kiểm tra GET /api/academic/deeptutor/readiness?deep=true với tài khoản QA, yêu cầu đủ các cờ, kiểm tra mô hình sinh và embedding thật. Dùng PDF mẫu có quyền sử dụng, ghi hash, tạo trường, kỳ thi, quy chế và các môn. Thực hiện stage, index có bằng chứng tệp, proposal, spine, pages, mở biểu đồ và trích dẫn. Đối chiếu job, KB, ID trang và snapshot thực. Thử actor khác, retry, timeout, sửa một khối và kiểm mất rà soát. Người quản lý quyết định lại, duyệt từng môn, thử lỗi để kiểm rollback rồi chủ động xuất bản trên QA. Mở lại job, chương trình và Blueprint, đối chiếu nội dung, nhãn, FK, unique, số dòng trước/sau và phản hồi lỗi đã che thông tin. Chưa có bằng chứng toàn bộ chuỗi thật này.

## Kiểm chứng sau tích hợp tại checkout chính

- SHA checkout trong lúc chạy là bc4018dd81283fb5abaa26419e0f694125179b62. SHA mã được chạy là e77c3109c41dbcc0ad1c4bfa5e1246278acd10b8. git diff --stat e77c3109c41dbcc0ad1c4bfa5e1246278acd10b8 bc4018dd81283fb5abaa26419e0f694125179b62 chỉ có bốn báo cáo, không có thay đổi mã giữa hai SHA.
- Backend restore và build Release đạt. Test toàn solution đạt 139/139, không lỗi hoặc bỏ qua. Cờ SQL chỉ kết nối hai LocalDB dùng riêng cho QA. Catalog ghi CRUD là TPAI_Stab_f7e4b5613d93_Test, catalog chỉ đọc là TPAI_Read_c6bb6dbe5048_Test. Không xóa database sau kiểm thử.
- Frontend đạt 54/54 test. Build đạt với entry JS 351,81 kB, gzip 104,16 kB. Chromium kiểm tra 4 trường hợp trên bản dist của checkout chính, dùng phản hồi API tổng hợp.
- DeepTutor được mô phỏng cho thao tác ghi. Các lần chạy không xác nhận dịch vụ Knowledge, Books hoặc embedding thật. LIVE_E2E = BLOCKED.
- Nhật ký lệnh nằm ngoài repo tại P:/tpai-qa-p0p2/integrated-restore, integrated-build, integrated-tests, integrated-vitest, integrated-vite-build và integrated-browser.
