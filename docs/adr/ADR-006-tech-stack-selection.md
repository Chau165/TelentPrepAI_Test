# ADR-006: Lựa chọn Tech Stack ban đầu (NET 8 Modular Monolith, React 18 SPA, PostgreSQL 16)

> Quyết định lịch sử cho scaffold ban đầu. Workspace Academic Manager hiện tại
> dùng SQL Server; các Docker Compose/PostgreSQL scaffold trong root không phải
> deployment path đã xác nhận cho ứng dụng hiện hành.

- **Trạng thái:** Accepted
- **Ngày:** 02/12/2026
- **Dự án:** TalentPrep AI (TPAI)

## Bối cảnh
Dự án TalentPrep AI yêu cầu hiệu năng ổn định cho giao dịch đặt lịch có khóa đồng thời (atomic locking), mô hình dữ liệu quan hệ 32 bảng chặt chẽ, công thức toán học LaTeX mượt mà trên trình duyệt, và khả năng triển khai gọn nhẹ trên một VPS Ubuntu 16GB RAM với 4 thành viên phát triển song song theo Vertical Slice.

## Quyết định
Chốt toàn bộ Tech Stack chuẩn cho toàn dự án:
1. **Backend (`C# .NET 8 LTS`):**
   - **ASP.NET Core Web API** làm nền tảng Modular Monolith với 7 projects (`SharedKernel`, 4 Modules, `Api`, `Tests`).
   - **DbUp (SQL-first migrations):** Thực thi `001_init_schema.sql` và `002_seed_pilot.sql` khi khởi động `TPAI.Api` để kiểm soát chính xác enum, partial unique index, check constraint và trigger PL/pgSQL.
   - **EF Core 8 (ORM thuần CRUD):** Chỉ dùng ánh xạ các bảng đã có trong PostgreSQL; **nghiêm cấm** tạo EF Core Migrations.
   - **Dapper:** Dùng cho các giao dịch khóa nguyên tử (`pg_advisory_xact_lock`, `SELECT ... FOR UPDATE`) trên `slots`, `bookings`, `package_entitlements`, `quota_ledgers`.
   - **FluentValidation**, **Swashbuckle (Swagger/OpenAPI)**, và **JWT Bearer Authentication**.
2. **Database (`PostgreSQL 16`):**
   - Toàn bộ cột thời gian dùng `TIMESTAMPTZ` lưu chuẩn UTC.
   - Trong mã nguồn C#, **cấm** sử dụng `DateTime.Now`; bắt buộc dùng `DateTimeOffset.UtcNow`.
3. **Frontend (`React 18 + TypeScript + Vite`):**
   - SPA sử dụng `Tailwind CSS`, `React Router`, `TanStack Query`, `Axios` (interceptor tự gắn JWT & UUID `Idempotency-Key`), và `KaTeX` (`MathText.tsx`) để hiển thị công thức Toán chuyên.
4. **Testing & Hạ tầng:**
   - `xUnit` + `Testcontainers.PostgreSql` chạy test tích hợp trên PostgreSQL 16 thật.
   - `Docker Compose` cho Local Dev (`docker-compose.yml`) và Production (`docker-compose.prod.yml` kèm `Caddy` reverse proxy tự cấp SSL qua `${APP_DOMAIN:-:80}`).
   - CI tự động hóa qua `.github/workflows/ci.yml`.

## Hệ quả
- **Tích cực:** Kết hợp sức mạnh kiểm soát SQL tuyệt đối (DbUp + Dapper) ở các điểm nóng concurrency với năng suất CRUD/API cao của EF Core 8 và .NET 8; đồng bộ hoàn toàn thời gian UTC giữa DB và Backend.
- **Đánh đổi:** Nhóm phát triển cần tuân thủ kỷ luật viết SQL migration thủ công đồng bộ với entity mapping trong EF Core.
