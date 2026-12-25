# TDD evidence for BookContentExtractor anchor scope

## User journey

As an academic reviewer, I want page-level source anchor aliases retained separately from block-level anchors so that each claim can preserve the scope of its source evidence.

## RED and GREEN

| Guarantee | Test | RED evidence | GREEN evidence |
|---|---|---|---|
| Page `sourceAnchors` alias is retained at lesson level while `params.anchors` stays on its block | `BookContentAnchorTests.ExtractLessons_preserves_page_alias_and_keeps_block_anchors_at_block_level` | The test expected the page anchor, but `ExtractLessons.SourceAnchors` was empty | Passed after `BookContentExtractor` combined page `source_anchors` and `sourceAnchors` fields |

## Validation

```powershell
dotnet build backend/src/TPAI.Module.ExamReadiness/TPAI.Module.ExamReadiness.csproj --no-restore --verbosity quiet
Copy-Item backend/src/TPAI.Module.ExamReadiness/bin/Debug/net8.0/TPAI.Module.ExamReadiness.dll backend/src/TPAI.Tests/bin/Debug/net8.0/TPAI.Module.ExamReadiness.dll -Force
dotnet build backend/src/TPAI.Tests/TPAI.Tests.csproj --no-restore -p:BuildProjectReferences=false --verbosity quiet
dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-build --no-restore --filter 'FullyQualifiedName~BookContentAnchorTests|FullyQualifiedName~Gate3DeepTutorTests.BookContent' --logger 'console;verbosity=minimal'
```

Both builds succeeded with 0 warnings and 0 errors. The targeted selection passed 5 tests and failed 0.

## Limits

The change preserves the page alias and keeps block-level anchors separate. It does not validate source document hashes, page ranges, quote existence, or claim support. No original PDF was available.
