# Manifest chuyển implementation audit DeepTutor

## Phạm vi Git

- Repository đích: `https://github.com/Chau165/TelentPrepAI_Test.git`.
- Worktree đích: `P:\TelentPrepAI_Test`.
- Worktree nguồn audit: `P:\TelentPrepAI_Test__codex_deeptutor_audit`.
- Source audit HEAD: `c11a90a60dd1355eba698d37ef7505c19867efbe`.
- Destination base commit: `783fb30e824e6dd2a87acb857e85f04c1e18c93` trên `feat/interactive-builder-left-sidebar`.
- Remote `origin/main` tại preflight: `ac9c2bb3c85a0aae696b96aeed60c294d04d8d39`.
- Cây Git của destination base và `origin/main` giống nhau trước migration, cùng tree SHA `1f22a1759d0bd426264861c4fa1f8c2b9b455d3d`. Vì vậy nhánh mới giữ nguyên toàn bộ nội dung file của main hiện hành, dù base commit mang tên nhánh feature.
- Nhánh đích mới: `feature/deeptutor-curriculum-taxonomy-audit`.

## Commit nguồn được chuyển

| Source commit | Commit mới ở destination | Nội dung |
|---|---|---|
| `6f673a9c38d78977ad2b2ffe00404d3de542bf3f` | `70732b2` | Test đỏ cho coverage false positive |
| `cd7acef25ab5984f4f110aa922bac7daff1eea94` | `268ed12` | Sửa nhận diện phủ định exact/partial |
| `2ed54a966bdc43faaf2f3d65bd1a62097a080b2d` | `ef13968` | Review skill/objective và tài liệu audit |
| `d8621ac40eed420b8e02c47f5926ed6ce20f55e5` | `4fecb3d` | Cập nhật audit theo kiến trúc main hiện hành |
| `c11a90a60dd1355eba698d37ef7505c19867efbe` | `90b6508` | Bằng chứng kiểm thử frontend |

Cherry-pick tạo SHA mới nhưng giữ nội dung commit. Năm commit đã chuyển, ngoài commit manifest này.

## Manifest từng file

SHA-256 được tính độc lập trên file ở source audit HEAD và destination sau cherry-pick. Mỗi cặp hash trùng hoàn toàn.

| File hoặc thay đổi | Source status | Destination status | Verification result |
|---|---|---|---|
| `backend/src/TPAI.Module.ExamReadiness/Academic/LessonQuality.cs` | Modified | Có, SHA-256 `09C6FB5AA57F635E5C2D579025FE6C1A99B972F787FA556E1141298F9FB7181A` | PASS |
| `backend/src/TPAI.Module.ExamReadiness/Academic/SourceCoverage.cs` | Modified | Có, SHA-256 `C3E5EEBBCCF51422C81DC9B1A53663168FA4892797D056D24D11B564BC6FE7B7` | PASS |
| `backend/src/TPAI.Tests/Fixtures/source-coverage-cases.json` | Added | Có, SHA-256 `526DEAD26AD0425D7976AE87CFA11D65C4E019EDA9E953D116636B0905AFBA0C` | PASS |
| `backend/src/TPAI.Tests/LessonQualityTests.cs` | Modified | Có, SHA-256 `FD4F509BC7D4073E25159B8AB40EC83DEE1AAE03E1F5ECC42404B9D6753B4A48` | PASS |
| `backend/src/TPAI.Tests/SourceCoverageTests.cs` | Added | Có, SHA-256 `9F0E90CB02318000D0C2E26B503CA89E74BDE4CE71B54E70FD4C5D83A3139E0A` | PASS |
| `backend/src/TPAI.Tests/TPAI.Tests.csproj` | Modified | Có, SHA-256 `7A0CE2BB3BFD8297E53C05396139584B8A6675732AD211B8E361E1331F5A391F` | PASS |
| `docs/audits/deeptutor-curriculum/00-baseline-and-data-lineage.md` | Added | Có, SHA-256 `62A5CB604D52C23A6C4B572FDAEBBEEDC81617AA5D0D53BDBB591C9858BF635D` | PASS |
| `docs/audits/deeptutor-curriculum/01-root-cause-audit.md` | Added | Có, SHA-256 `C4D05E8070FD75888661396C1180866EE69F2A4F17BD0BA6FFA9360A7DFF4009` | PASS |
| `docs/audits/deeptutor-curriculum/02-architecture-options-and-adrs.md` | Added | Có, SHA-256 `F24AF22869F3A95E0E492424FC6945BDB609F1A140DCA2AAB7671CFF34E127D7` | PASS |
| `docs/audits/deeptutor-curriculum/03-contracts-and-migration-plan.md` | Added | Có, SHA-256 `A574B77A95CB6E3E3B1DE8CDC5DAA3E0A94B3E1B2481BA303FE3C2A919F06CC2` | PASS |
| `docs/audits/deeptutor-curriculum/04-implementation-backlog.md` | Added | Có, SHA-256 `2D29952F3A1694767AACD98E31C5294CE309556CA38A84513223B75A4A7A6ABA` | PASS |
| `docs/testing/deeptutor-curriculum-taxonomy-audit.tdd.md` | Added | Có, SHA-256 `315A098D49768CBF97E7BDF0D567D42A8BCC3B94BDD67CDEEE1F0D74D49C24BB` | PASS |

Tổng cộng 12 path từ source audit, gồm 4 file sửa và 8 file mới. Không có file xóa hoặc đổi tên. Source audit worktree sạch, không có thay đổi/untracked cần chuyển. Không có SQL migration, dependency, lockfile hoặc cấu hình application thuộc 5 commit audit. `006_interactive_activities.sql` nằm trong baseline `main`, không phải nội dung được chuyển.

## Bảo toàn công việc có sẵn tại destination

Lúc preflight, destination có 7 file tracked đang sửa và 8 dòng untracked trong `git status --short`, tương ứng 9 file untracked. Không file nào trùng 12 path audit. Chúng không được stage hoặc commit trong migration này. Một test SQL Server trong file test đang sửa sẵn (`SqlServer_Setup_AllowsMissingOfficialRuleReference`) được suite chạy nhưng bị skip do hạ tầng SQL Server không bật.

## Kiểm thử sau migration trong destination

- `dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --logger 'console;verbosity=minimal'` — 219 passed, 0 failed, 8 skipped, tổng 227. Tám test cần SQL Server/integration setup chưa bật.
- `npm ci --no-audit --no-fund` trong `frontend` — cài 354 package theo lockfile. npm cảnh báo install script `esbuild` đang chờ approval theo cấu hình.
- `npm test -- --reporter=dot` — 13 test files, 128 passed.
- `npm run build` — TypeScript check và Vite production build thành công, 1.935 modules transformed.
- Không chạy live DeepTutor, SQL Server migration, database publish hoặc end-to-end service test.

`node_modules` và `frontend/dist` là output ignore, không được stage. Không có migration hoặc production DB operation nào được thực hiện.
