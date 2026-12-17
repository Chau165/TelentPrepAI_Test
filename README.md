# TalentPrep AI — Academic Manager + DeepTutor

Workspace này chứa .NET 8 modular monolith (4 module), React/Vite Academic
Manager Main Flow 1, SQL Server mappings/migrations và source DeepTutor Apache-2.0
được vendored tại `vendor/deeptutor` từ commit
`1961fbe95a16f03c9e0b79834c4b9344454e42a0` (`v1.7.7`). DeepTutor vẫn chạy như
dịch vụ Python riêng; Ollama cung cấp embedding 768 chiều, 9Router là gateway
LLM. Mỗi thành viên dùng DB/credentials/runtime riêng.

## Bắt đầu trên Windows

```powershell
git clone https://github.com/Chau165/TelentPrepAI_Test.git
cd TelentPrepAI_Test
Copy-Item .env.example .env.local
# Sửa .env.local bằng SQL Server/database và secrets riêng; không commit file.
.\scripts\doctor-local.ps1
.\scripts\bootstrap-local.ps1 -DryRun
.\scripts\bootstrap-local.ps1
.\scripts\start-local.ps1
```

Scripts tạo Python venv và runtime dưới `.local/`; Ollama binary/model phải được
cài riêng và model chỉ tải sau khi được yêu cầu rõ.
Điền các URL service riêng trong `.env.local`; URL remote cần HTTPS. Clone mới
không tự đoán DeepTutor, Ollama hoặc 9Router endpoint. Cài Ollama cục bộ chỉ bind
loopback; workspace startup giới hạn DeepTutor/API vào loopback.
`scripts/stop-local.ps1` dừng process do workspace quản lý; regression bằng
`scripts/test-local.ps1`.

> **SQL Server:** repo hiện chưa chứa baseline DDL để tạo DB mới. Không
> chạy legacy PostgreSQL migrations/seeds. Migration SQL Server 003 là additive
> và chỉ dùng trên baseline hợp lệ sau review; `Database__ApplyMigrations=false`
> mặc định. Read-only smoke xác nhận catalog LocalDB `_Test` rỗng rồi chỉ tạo
> SQL từ EF model, không đọc bảng nghiệp vụ; cần `ApplicationIntent=ReadOnly`.
> CRUD smoke phá hủy dữ liệu.
> Không dùng database populated/review cho teammate checkout.
> Xem `database/README.md` và `docs/setup/windows-local.md`.

> **Lưu ý tài liệu:** `docs/adr/ADR-001`, `ADR-003`, `ADR-007` và các tài liệu
> PostgreSQL mô tả quyết định/scaffold lịch sử; không dùng chúng như hướng dẫn
> triển khai ứng dụng SQL Server hiện tại.
> Một số tài liệu thiết kế `.docx` đang bị loại khỏi public checkout; chỉ thêm
> lại sau khi chủ sở hữu duyệt nội dung, quyền chia sẻ và metadata.

Schema export từ SQL Server nội bộ không nằm trong bản public. Không dùng export
nội bộ như baseline DDL hoặc gửi kèm checkout mới.

**Trạng thái phát hành:** checkout công khai hiện chưa tự dựng được database hoặc
manager account. Cần baseline DDL và provisioning được duyệt trước khi đăng nhập;
Compose root là scaffold PostgreSQL lịch sử, không phải deployment path hiện tại.


## Cấu trúc

```text
backend/                 .NET 8 API, bốn module, tests và migration SQL Server
frontend/                Academic Manager React/Vite
vendor/deeptutor/        DeepTutor v1.7.7 source + upstream licenses/notices
database/                Hướng dẫn DB và giới hạn baseline
scripts/                 doctor/bootstrap/start/stop/test cho Windows
docs/design/             UX audit và specification Main Flow 1
docs/integrations/       DeepTutor/Ollama/9Router PoC và vận hành
docs/setup/              Cài đặt cục bộ và onboarding nhóm
.local/                  secrets, venv, runtime, model, DB-adjacent data/log (ignored)
```

## Kiểm thử

```powershell
.\scripts\test-local.ps1
# Hoặc chạy riêng:
dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-restore --verbosity quiet
npm test --prefix frontend -- --reporter=dot
npm run build --prefix frontend
```

SQL smoke bị bỏ qua mặc định. Read-only smoke chỉ chạy qua
`scripts/test-local.ps1 -RunSqlServerReadOnlySmoke`; CRUD có tính phá hủy và chỉ
chạy qua `scripts/test-local.ps1 -RunSqlServerCrudSmoke`. Cả hai yêu cầu LocalDB
catalog kết thúc `_Test`; CRUD yêu cầu kết nối ghi được.

## Bảo mật và cấp phép

- Không commit `.env.local`, `.local`, SQL dumps, logs, venv, Ollama/model,
  uploaded/private documents hoặc DeepTutor generated Knowledge Bases.
- `backend/migrations/002_seed_pilot.sql` đã được rút thành tombstone; test seed
  cũ có account hash/PII-like đã bị loại.
- TalentPrep source dùng MIT theo `LICENSE`; DeepTutor runtime vendored có
  Apache-2.0 và `THIRD_PARTY_NOTICES.md`. Dependency/service riêng vẫn theo
  license/terms của chúng.
- SQL Server, hosted 9Router, tài khoản, model/runtime và Knowledge Base không
  được tái tạo chỉ bằng `git clone`.

Hướng dẫn nhóm: `docs/setup/team-onboarding.md`. Đối chiếu tính năng/API và giới
hạn UI: `docs/design/mainflow1-academic-ux-audit.md`.
