# DeepTutor vendor provenance

- Upstream: https://github.com/HKUDS/DeepTutor
- Vendored snapshot: release tag `v1.7.7`, commit
  `1961fbe95a16f03c9e0b79834c4b9344454e42a0`.
- License: Apache License 2.0. The verbatim upstream `LICENSE` and
  `THIRD_PARTY_NOTICES.md` are retained in `vendor/deeptutor/`.
- Snapshot: copied from the verified local checkout at that commit. Ordinary
  source files are vendored; nested `.git`, Python environments, bytecode,
  generated Knowledge Bases/books/indexes, credentials, model files and private
  source documents are excluded.
- Public release allowlist carries source-checkout runtime, CLI/WebSocket/SDK,
  full web source, tests, module manifests, dependency manifests and upstream
  docs/licenses/notices needed to build, test and verify the pinned snapshot.
  Runtime data, generated web bundles, dependencies, upstream `.github` workflows
  and maintainer files, and agent instructions are excluded. Build/test scripts and
  small documented public parser fixtures remain. The generated PDF contains only
  synthetic DeepTutor test material, and the legacy MinerU fixture records its
  official public-schema provenance. User documents, model files and runtime data
  are excluded.
- Application source remains unchanged. Release dependency lockfiles are
  refreshed to patched versions within declared ranges. DeepTutor web pins
  `unzipper` 0.12.5 via npm override: ExcelJS 4.4.0 otherwise resolves the
  vulnerable 0.10.x line, and its workbook reader uses the streaming `Parse`
  API. Verify the spreadsheet preview and dependency graph when refreshing this
  override.
- The Llama.cpp provider icons are included with the unmodified upstream
  `BRAND-USAGE.txt`, license and source attribution. Upstream permits commercial
  redistribution for identifying or referring to Llama.cpp; the restrictions
  against implied endorsement and unrelated use remain applicable.

No local application-source patches are applied to the vendored snapshot.
TalentPrep keeps its integration in the .NET API and does not merge or modify
the upstream application.

## Update procedure

1. Review upstream release, commit, license and notices.
2. Copy a full source snapshot into a clean staging directory without `.git`,
   generated data or runtime dependencies.
3. Review file paths, source-completeness areas, license files, binary sizes
   and security scans; record the new exact SHA and any patch diff here.
4. Run TalentPrep integration and setup checks before replacing the current
   vendored snapshot. Keep the existing local runtime/data separate.

DeepTutor dependencies retain their own licenses and service terms. The
upstream notices file lists additional notices; this provenance is not a claim
that all dependencies are licensed under Apache-2.0.
