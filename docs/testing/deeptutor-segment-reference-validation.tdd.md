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

- Coverage percentage was not collected. `TPAI.Tests.csproj` does not declare a coverage collector, and this change only modifies one predicate with focused behavior coverage.
- The actual `pg_2ffa3b635e` provider payload and persisted incident job were unavailable in local staging. This proves the segment-reference defect against a deterministic schema-shaped fixture, but does not prove that this predicate caused the screenshot incident.
- No schema, migration, API, or frontend changes were made.
