# TDD evidence for anchor-backed provenance classification

## User journey

As an academic reviewer, I want a source anchor that does not overlap the claim text to remain unverified so that an unrelated citation cannot make AI-authored content appear source-derived.

## RED and GREEN

| Guarantee | Test | RED evidence | GREEN evidence |
|---|---|---|---|
| A valid Knowledge Base anchor with an unrelated snippet does not classify the claim as `SOURCE_DERIVED` | `AcademicProvenanceTests.Unrelated_anchor_snippet_does_not_establish_source_derived_provenance` | Expected `UNVERIFIED`, actual `SOURCE_DERIVED` | The test passed after requiring the normalized claim text to contain the anchor snippet |

## Validation

```powershell
dotnet build backend/src/TPAI.Module.ExamReadiness/TPAI.Module.ExamReadiness.csproj --no-restore --verbosity quiet
Copy-Item backend/src/TPAI.Module.ExamReadiness/bin/Debug/net8.0/TPAI.Module.ExamReadiness.dll backend/src/TPAI.Tests/bin/Debug/net8.0/TPAI.Module.ExamReadiness.dll -Force
dotnet build backend/src/TPAI.Tests/TPAI.Tests.csproj --no-restore -p:BuildProjectReferences=false --verbosity quiet
dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-build --no-restore --filter 'FullyQualifiedName~AcademicProvenanceTests|FullyQualifiedName~AcademicIntegrityRepairTests|FullyQualifiedName~BlueprintCitationSyncTests|FullyQualifiedName~Gate3DeepTutorTests.BookContent' --logger 'console;verbosity=minimal'
```

Both builds succeeded with 0 warnings and 0 errors. The regression selection passed 21, skipped 7 SQL Server tests, and failed 0.

## Scope and residual risk

The change blocks provenance classification based only on an anchor's presence. Textual overlap is still heuristic and does not establish semantic support for every claim in a block. The UI and approval flow still need per-item evidence and an independent verifier before this can be considered a complete provenance control. No source PDFs or live DeepTutor calls were used.
