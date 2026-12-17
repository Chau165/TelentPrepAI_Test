# TDD Evidence — Main Flow 1 Gate 3 (DeepTutor real integration)

Nguồn yêu cầu: đặc tả Gate 3 trong phiên này (không dùng file `*.plan.md`). User journeys rút từ đặc tả Gates A–F.
Khác biệt có chủ ý so với skill mặc định: **không tạo checkpoint commit** vì đặc tả của chủ sở hữu cấm commit/push khi chưa được phép; RED/GREEN được ghi tại đây thay thế. Coverage 80% toàn repo không có công cụ đo trong dự án (chưa tham chiếu coverlet) — ghi nhận là khoảng trống, không bịa số.

## Chu trình 1 — Health/readiness + indexing classifier + book extractor (Gate D/E pure logic)

| # | Đảm bảo | Test | Loại | Kết quả |
|---|---|---|---|---|
| 1 | Health chỉ coi là khỏe khi 2xx + JSON object; 401/403/404/500/HTML đều không khỏe | `Gate3DeepTutorTests.Health_OnlyHealthyWhen2xxAndJsonObject` (6 trường hợp) | unit (fake handler) | PASS |
| 2 | Mất kết nối → không khỏe | `Health_Unreachable_IsNotHealthy` | unit (fake handler) | PASS |
| 3 | `indexing-readiness.ready=true` một mình không được công nhận INDEXED | `Indexing_ParserReadyAlone_IsNotSucceeded` | unit | PASS |
| 4 | `percent=100` không có bằng chứng tệp không được công nhận thành công | `Indexing_Percent100WithoutFileEvidence_IsNotSucceeded` | unit | PASS |
| 5 | Terminal + bằng chứng tệp → Succeeded kèm bằng chứng | `Indexing_TerminalSuccessWithFileEvidence_IsSucceeded` | unit | PASS |
| 6 | Trạng thái lỗi → Failed kèm lý do | `Indexing_FailedStatus_IsFailed` | unit | PASS |
| 7 | Đang xử lý → InProgress | `Indexing_RunningStatus_IsInProgress` | unit | PASS |
| 8 | Chỉ tiêu đề → không substantive | `BookContent_TitlesOnly_IsNotSubstantive` | unit | PASS |

RED: lần chạy đầu không biên dịch được (thiếu `IndexingClassifier`, `BookContentExtractor`, `DeepTutorHealth.Healthy`) — compile-time RED hợp lệ. GREEN: 15/15 sau khi triển khai (handler giả — ghi nhãn unit, không phải bằng chứng live).

## Chu trình 2 — Payload thật từ DeepTutor đã cài

| # | Đảm bảo | Test | Loại | Kết quả |
|---|---|---|---|---|
| 9 | Payload terminal thật (`stage:completed, indexed_count:1, file_name:""`) → Succeeded | `Indexing_RealCompletedPayloadWithIndexedCount_IsSucceeded` | unit từ payload thật đã bắt | Đầu tiên FAIL runtime (Unknown) → sửa classifier → PASS |
| 10 | `completed` không có bằng chứng lập chỉ mục → không Succeeded | `Indexing_CompletedWithoutIndexedEvidence_IsNotSucceeded` | unit | PASS |
| 11 | Trang thật `{page:{blocks:[section payload intro/subsections.body, params.anchors]}}` → substantive + giữ citations từ anchor | `BookContent_RealSectionPayload_IsSubstantiveWithAnchors` | unit từ payload thật đã bắt | Đầu tiên FAIL runtime (page id rỗng) → unwrap `page` + khóa `intro`/`anchors` → PASS |
| 12 | Liệt kê trang từ spine `{chapters:[{pages:[...]}]}` | `BookContent_SpinePages_AreEnumeratedWithIdsAndTitles` | unit | PASS |

## Chu trình 3 — Payload Book thật (section/compile)

| # | Đảm bảo | Test | Loại | Kết quả |
|---|---|---|---|---|
| 13 | Body thật (giải thích + ví dụ `2x+1=5`) → substantive và giữ citation | `BookContent_RealBodyText_IsSubstantiveAndKeepsCitations` | unit | PASS |

Tổng Gate 3 unit: **19/19 PASS** (`dotnet test --filter Gate3DeepTutorTests`), gồm thêm test hồi quy timeout:

| 14 | `HttpClient` mặc định 100 giây không được cắt lời gọi sinh dài (lỗi thật gặp khi demo: confirm-proposal ~97 giây bị cắt) | `ClientConstructor_DisablesHttpClientTimeout_PerOperationTokensGovern` | unit | Đầu tiên FAIL runtime (thực tế 100s) → constructor của client đặt `Timeout=InfiniteTimeSpan`, timeout theo thao tác bằng CancellationToken → PASS |

Historical verification: backend/frontend regression passed on an internal local workspace. A previous SQL Server CRUD run used private internal data and is not reproducible from this public checkout. Default tests skip all SQL Server access; SQL smoke requires an explicit LocalDB `_Test` target.

## Bằng chứng live (tách riêng, không trộn unit)

- Gate A: `deeptutor serve` tại 127.0.0.1:8001 — KB health 200, Books health 200, auth status 200 (local mode).
- Gate B: Ollama `nomic-embed-text` /api/embed → `[768,768]`; KB config `embedding_status:ready`, dimension 768, `readiness_verified:true`; corpus chứa ví dụ `2x+1=5`.
- Gate C: `config apply --check/apply` OK; DeepTutor-originated `POST /api/books` 200 (~5–13s), `confirm-proposal` 200 (~97s), `compile-page` 200 (~226s/trang).
- Gate D: sửa bug `ready=>INDEXED`; tiến độ thật `processing_documents → completed (indexed_count=1)`; readiness phân lớp + `?deep=true`.
- Gate E/F: internal end-to-end smoke completed; repeat with independently provisioned services as described in `docs/integrations/deeptutor-mainflow1-poc.md`.

## Khoảng trống đã biết

- Chưa có measure coverage phần trăm (không có coverlet trong project); các test trên tập trung vào hành vi Gate D/E mới + hồi quy toàn bộ suite được chạy riêng ở bước cuối.
- Chưa có E2E trình duyệt tự động (Playwright không có trong dự án); public checkout does not include internal database or generated artifacts.
