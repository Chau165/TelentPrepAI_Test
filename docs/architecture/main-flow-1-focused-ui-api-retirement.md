# Main Flow 1 focused workspace — UI and legacy API retirement (2026-12-20)

## Decision

The single primary authoring entry point is /academic. It owns the five stages:

1. Configure school / exam / subject (POST /api/academic/flow/).
2. Upload and index source (POST /api/academic/sources/stage, POST /api/academic/sources/{id}/index, GET /api/academic/flow/{id}/sources).
3. Generate DeepTutor blueprint (POST /api/academic/flow/{id}/revisions).
4. Review and edit lesson revisions, citations and evidence.
5. Approve and publish using separate human gates (/flow/{id}/approve, /flow/{id}/publish).

The previous independent manual CRUD pages are not required as steps in this workflow. The primary left sidebar, old Overview dashboard and duplicate AI Studio entry are removed/redirected. Historic data management pages remain directly addressable via "Công cụ nâng cao" until records and consumers are migrated. Hiding a menu is not permission to destroy stored data.

## API dependency inventory

| API path/family | New Main Flow 1 consumer | Decision |
|---|---|---|
| /api/academic/auth/login, /me | Auth and RBAC | Keep |
| /api/academic/flow/* | Setup, revisions, reviews, approval, publish, directory | Keep |
| POST /api/academic/sources/stage | Blueprint document upload | Keep |
| POST /api/academic/sources/{id}/index | Blueprint indexing | Keep |
| GET /api/academic/deeptutor/readiness | Service diagnostics | Keep |
| GET /api/academic/generation-jobs* | Progress and historic job inspection, including blueprint jobs | Keep |
| /health, /ready | API and database health | Keep |
| POST /api/academic/curricula/{id}/generate-draft | None: old AI Studio used a separate legacy generation flow | Removed; old AI Studio authoring route redirects to /academic |
| POST /api/academic/questions/generate-drafts | None: endpoint always returned 503/BLOCKED | Removed |
| POST /api/academic/sources/{id}/link | Not in new flow; used by old manual Sources page | Retained for legacy data maintenance |
| /api/academic/curricula, /curricula/{id}/units, /curricula/{id}/publish, /curricula/{id}/clone, /lessons/{id} | Not in new authoring UI; used by manual maintenance pages and old content | Retained pending consumer/data migration audit |
| /api/academic/schools, /rulesets, /tracks, /subjects, /domains, /topics, /skills | Persisted entities used by new flow and future interactive curriculum; old CRUD screens still consume them | Keep; do not delete tables or existing API without migration |
| /api/academic/questions* including submit/review/approve | Distinct question bank and governance, not equivalent to DeepTutor lesson generation | Keep, secondary tools only |

Compatibility: Removing the two POST endpoints is a breaking API change for any external client that still calls them. Before merging, review API access telemetry, non-repository clients, and any deployed version of old AI Studio. No migration/database deletion or external DeepTutor changes are included. The legacy TypeScript AI Studio component is retained temporarily for historic test coverage but is no longer routed as an authoring page; its old client method is not reachable from the production navigation.

## UX criteria

- One primary authoring destination; the 5-step progress control remains inside it.
- Existing academic flows can be reopened by the header selector, with a separate Tạo hồ sơ khác action.
- Service health is accessible independently from a compact top-bar link.
- Historic manual tools are disclosed only on demand, never presented as compulsory setup steps.
- Keyboard navigation, sign-out, responsive widths and review/publish human gates are preserved.
- Mobile steps scroll horizontally rather than compressing five labels into unreadable columns.

## Before the next API retirement

1. Gather external clients and historic link usage for the remaining manual write APIs.
2. Export/back up records and assess any migration for managed vs non-managed curricula.
3. Replace or retire standalone Sources/Curricula/Question routes only after owner acceptance; keep all read/job/provenance endpoints needed by Student and Interactive Builder.
4. Add contract tests for historical content and SQL integration before deleting endpoint families.
5. Verify a real PDF -> DeepTutor -> blueprint -> citation review -> published curriculum QA flow; do not treat mocked unit tests as live E2E.
