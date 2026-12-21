# Kiến trúc tổng thể: Multi-Subject AI Interactive Builder, Student Learning Runtime & Left-Sidebar Redesign

## 1. Kiến trúc Modular Monolith (4 Module, Không vòng lặp phụ thuộc)

```mermaid
flowchart LR
  subgraph Client["Trình duyệt (React 18 + Vite + Lazy Registry)"]
    AUI["Academic Workspace\n(Left Sidebar 5 nhóm ưu tiên)"]
    SUI["Student Portal\n(Left Sidebar 3 mục: Bài học, Hoạt động, Tiến độ)"]
    REG["Static Lazy ActivityRenderer Registry\n(8 môn học — Zero Dynamic Code Exec)"]
    AUI --> REG
    SUI --> REG
  end

  subgraph Api["TPAI.Api (Minimal API Composition Root)"]
    EP1["/api/academic/flow/*\nMain Flow 1 (5 bước DeepTutor)"]
    EP2["/api/academic/interactive/*\nInteractive Builder Management + Dry-Run"]
    EP3["/api/student/*\nStudent Runtime + Evidence + Mastery"]
  end

  subgraph Modules["Modular Monolith (.NET 8)"]
    ER["TPAI.Module.ExamReadiness\n(Academic + Interactive Builder + Outbox Worker)"]
    LR["TPAI.Module.Learning\n(Taxonomy + LearningSession + Mastery + Evidence)"]
    PW["TPAI.Module.PlatformWorkspaces\n(Users/Roles/RBAC/AuditLogs)"]
    SK["TPAI.SharedKernel\n(SignedTokenService + PasswordHasher)"]
  end

  subgraph External["Nhà cung cấp tách biệt"]
    DT["DeepTutor\n(Chỉ sinh tri thức/sách DRAFT)"]
    LLM["Interactive Builder Provider\n(9Router / Deterministic Template Fallback)"]
    SQL["SQL Server\n(60 bảng lõi + 6 bảng Migration 006)"]
  end

  AUI --> EP1
  AUI --> EP2
  SUI --> EP3
  EP1 --> ER
  EP2 --> ER
  EP3 --> ER
  ER --> LR
  ER --> PW
  ER --> SK
  EP1 -.-> DT
  ER -.-> LLM
  ER --> SQL
  LR --> SQL
  PW --> SQL
```

## 2. Đường đi dữ liệu thật từ PDF đến Chứng cứ Học tập Học sinh

```text
PDF -> DeepTutor (Knowledge/Books) -> academic_flows.History (DRAFT)
    -> Quản lý học thuật rà soát nội dung & trích dẫn
    -> BlueprintApply.Commit(publish: false) -> SQL COMMIT (CurriculumVersion DRAFT, LessonContent DRAFT, Subject/Domain/Topic/Skill)
    -> Post-Commit Hook (cô lập, không bao giờ rollback phê duyệt)
    -> CanonicalLessonAdapter -> dbo.canonical_lesson_snapshots (immutable)
    -> InteractiveOutboxService -> dbo.interactive_generation_jobs (QUEUED, deduplication_key UNIQUE)
    -> InteractiveBuilderBackgroundService -> ActivityPlanner -> Provider / Safe Template Fallback
    -> ActivitySpecValidator (Zero-eval allowlist + 8 domain validators) -> dbo.interactive_activities (DRAFT)
    -> Academic Dry-Run Preview & Review -> APPROVE (ACADEMICALLY_VERIFIED)
    -> BlueprintApply.Commit(publish: true) -> CurriculumVersion PUBLISHED + LessonContent APPROVED + Citations Verified
    -> Academic Interactive PUBLISH (kiểm tra đủ 5 cổng nguồn)
    -> Student Portal (/student/activities/:id nhận publicSpec đã tước đáp án ẩn)
    -> Tương tác thật -> POST /api/student/activities/:id/attempts (IdempotencyKey + Rate Limit)
    -> InteractiveGradingEngine (server-side 8 môn) -> InteractiveActivityAttempt + LearningSession + EvidenceRecord + MasteryRecord
```

## 3. Các đánh đổi thiết kế chính (Design Tradeoffs)

1. **Tách `InteractiveDbContext` (6 bảng Migration 006) khỏi 4 DbContext lõi (60 bảng):**
   - Bảo toàn 100% test kiểm tra parity `SqlServerModelInventoryTests` (60 bảng chuẩn đã đối chiếu production).
   - Cho phép chạy degrade an toàn (`503 MIGRATION_REQUIRED`) nếu cơ sở dữ liệu hiện hữu chưa được phép áp dụng Migration 006 mà **không làm ảnh hưởng hay hỏng bất kỳ luồng Main Flow 1 nào**.
2. **Renderer tĩnh lazy-loaded thay vì thực thi mã JSX/HTML do AI sinh:**
   - Loại bỏ hoàn toàn rủi ro XSS / arbitrary JS execution từ output của LLM.
   - Đảm bảo bundle khởi động nhẹ (mỗi renderer 1 chunk riêng qua `React.lazy`), hỗ trợ bàn phím đầy đủ WCAG 2.2 AA, và có thể kiểm thử xác định 100% ở cả JSDOM lẫn trình duyệt thật.
3. **Đánh giá thư viện ngoài:**
   - 8 renderer v1 dùng React + SVG vector nội bộ (`CC0-1.0-TalentPrep-Vector`) + KaTeX đã cài sẵn → **0 phụ thuộc ngoài mới, 0 rủi ro bản quyền tile/ảnh/mô hình, tăng kích thước bundle tối thiểu**.
   - Các thư viện chuyên sâu (`JSXGraph`, `MapLibre` kèm nguồn tile có phép, `3Dmol.js` kèm dữ liệu phân tử đã kiểm tra bản quyền, `H5P`, `Three.js`) được giữ làm lộ trình mở rộng giai đoạn sau khi có tài sản và giấy phép rõ ràng, không nhồi vào gói v1.
4. **Không tạo microservice mới:**
   - `TPAI.Module.ExamReadiness.Interactive` đóng vai trò ranh giới service/worker nội bộ độc lập (config, queue, retry, cost cap, telemetry riêng), tránh độ phức tạp vận hành phân tán không cần thiết ở quy mô hiện tại.
