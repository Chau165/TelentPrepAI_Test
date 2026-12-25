# DeepTutor segment reference validation

## Source and user journey

- Source prompt: `C:\Users\Surface\Downloads\TalentPrep_DeepTutor_CompilingPages_Fix_Codex_Prompt.md`.
- Journey: As an Academic Manager, I want a page with a matching knowledge-base identity and a document-segment reference to compile, so valid source evidence is not rejected as a foreign knowledge base.

## RED/GREEN evidence

| Guarantee | Test | RED evidence | GREEN evidence |
|---|---|---|---|
| A KB anchor with the expected `kb_name` may carry a `ref` beginning with `tpai-` without being classified as a foreign KB. | `TPAI.Tests.NativeDeepTutorTests.Native_page_requires_evidence_and_resumes_same_book("segment-ref")` | `dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-restore --filter FullyQualifiedName~Native_page_requires_evidence_and_resumes_same_book -p:BuildProjectReferences=false --verbosity minimal` — failed 1, passed 6. Failure was `Trang hoặc chương tham chiếu KB ngoài tài liệu đã chọn.` at `BlueprintBook.cs:446`. | `dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-restore --filter FullyQualifiedName~Native_page_requires_evidence_and_resumes_same_book -p:BaseOutputPath=C:\Users\Surface\AppData\Local\Temp\tpai-test-bin\ -p:UseAppHost=false --verbosity minimal` — passed 7, failed 0. |
| Existing missing-evidence, foreign-KB, malformed-objective, transient-page recovery, and taxonomy resolver behaviors remain covered. | `NativeDeepTutorTests`, `PageRecoveryTests`, `BlueprintTaxonomyResolverTests` | Existing focused baseline `NativeDeepTutorTests` — passed 6 before adding the reproducer. | Same focused command with all three test classes — passed 20, failed 0, skipped 0. |

## Coverage and limits

- Follow-up diagnosis of the real incident job `ae7d0067-7eca-4c44-a5cc-d15ed37ba439` confirmed the screenshot is its persisted `FAILED / COMPILING_PAGES` state from `2026-12-23 11:54:45` with `0/4` drafts. A read-only GET of the existing DeepTutor page showed `ready`, matching titles, 8 matching KB anchors with nonempty snippets, and zero page/chapter `learning_objectives`. All seven block `params.objectives` arrays were also empty. No source text or credential values were recorded.
- The prior segment-reference fix was not the cause of this incident. The confirmed incident failure was missing objectives, while the book-generation prompt did not request the `learning_objectives` field. The prompt now requests measurable, source-grounded chapter and page objectives with exact page-to-chapter alignment. The existing validator remains fail-closed when the provider returns none.
- Because the prompt is part of the idempotency key, the next generation request creates a new job and book instead of reusing the failed objective-less book. The existing failed job remains historical.
- TDD follow-up RED: `dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-restore --filter FullyQualifiedName~Native_page_requires_evidence_and_resumes_same_book -p:BaseOutputPath=C:\Users\Surface\AppData\Local\Temp\tpai-test-bin\ -p:UseAppHost=false -m:1 --verbosity minimal` — failed 6, passed 1 because the captured `user_intent` omitted `learning_objectives`.
- TDD follow-up GREEN: the focused three-class command recorded above — passed 20, failed 0, skipped 0 after adding the prompt requirement.
- Coverage percentage was not collected. `TPAI.Tests.csproj` does not declare a coverage collector, and this change only modifies one predicate with focused behavior coverage.
- The real page payload was inspected read-only, but the corrected flow has not yet been generated end-to-end. The configured browser bridge is offline, and no new DeepTutor book-generation request was issued during verification.
- No schema, migration, API, or frontend changes were made.
