# TDD evidence for bounded academic numeric verification

## Scope

The source mission was supplied as pasted text rather than a `*.plan.md` file. This TDD slice adds a bounded verifier for explicitly supplied numeric values. It does not yet connect verification records to lesson persistence, academic-manager review, or approval and publication gates.

## User journeys

- As an academic reviewer, I want a numeric claim compared with an explicitly supplied expected value and unit so that a mismatch is reported as incorrect.
- As an academic reviewer, I want a check without supporting evidence or outside the numeric verifier's scope to remain unverified so that the system does not overstate certainty.

## RED and GREEN evidence

| Behavior | Test | RED evidence | GREEN evidence |
|---|---|---|---|
| Numeric agreement records verifier method, version, timestamp, evidence reference, and content hash | `AcademicVerificationTests.Numeric_claim_matching_supported_expectation_is_verified_with_auditable_record` | Initial test build failed because `AcademicVerificationInput` did not exist | Passed in the final 9-test verifier selection |
| Numeric disagreement and unit mismatch are critical errors | `AcademicVerificationTests.Numeric_claim_that_disagrees_with_supported_expectation_is_incorrect`; `Numeric_claim_with_different_units_is_incorrect` | Same missing implementation compile-time RED | Both passed |
| Missing evidence and non-numeric claims are not reported verified | `Numeric_claim_without_supporting_evidence_requires_human_review`; `Semantic_claim_is_not_asserted_verified_by_numeric_checker` | Same missing implementation compile-time RED | Both passed |
| Tolerance is inclusive and negative tolerance is rejected | `Comparison_tolerance_is_inclusive_and_negative_tolerance_is_rejected` | Same missing implementation compile-time RED | Passed |
| Extreme finite decimal values do not overflow the verifier | `Extreme_finite_values_are_compared_without_overflowing_the_verifier` | Runtime RED with `System.OverflowException` at `AcademicVerification.cs:111` | Passed after replacing subtraction with overflow-safe boundary comparisons |
| Claim and evidence inputs are bounded before hashing | `Oversized_claim_and_evidence_are_rejected_before_hashing` | Runtime RED because the oversized claim did not throw | Passed after adding explicit input limits |
| Invalid numbers remain inconclusive and verifier-version changes invalidate the hash | `Unparseable_values_remain_inconclusive_and_verifier_version_invalidates_the_hash` | Initial implementation test | Passed |

## Commands and outcomes

The repository does not have RTK installed. Build and test commands ran with the API project references excluded because the running API holds its output DLLs. The module DLL was copied into the separate test output before test execution.

```powershell
dotnet build backend/src/TPAI.Module.ExamReadiness/TPAI.Module.ExamReadiness.csproj --no-restore --verbosity quiet
Copy-Item backend/src/TPAI.Module.ExamReadiness/bin/Debug/net8.0/TPAI.Module.ExamReadiness.dll backend/src/TPAI.Tests/bin/Debug/net8.0/TPAI.Module.ExamReadiness.dll -Force
dotnet build backend/src/TPAI.Tests/TPAI.Tests.csproj --no-restore -p:BuildProjectReferences=false --verbosity quiet
dotnet test backend/src/TPAI.Tests/TPAI.Tests.csproj --no-build --no-restore --filter 'FullyQualifiedName~AcademicVerificationTests|FullyQualifiedName~AcademicProvenanceTests' --logger 'console;verbosity=minimal'
```

The module and test project builds succeeded with 0 warnings and 0 errors. The final verifier/provenance selection passed 10 of 10. A later full backend run passed 273, skipped 9 SQL Server tests, and failed 0. Frontend tests passed 133 across 13 files and the production build succeeded.

## Guarantees and limits

- The verifier accepts only explicitly typed numeric claims and invariant-culture decimal values. It does not evaluate expressions or execute generated code.
- A value can be marked `VERIFIED` only when a non-empty evidence reference is supplied and the explicit numeric comparison passes within tolerance.
- Unit mismatch is `INCORRECT`. Unsupported claim types are `NEEDS_HUMAN_REVIEW`. Unparseable values are `INCONCLUSIVE`.
- The content hash includes claim content, values, units, evidence reference, provenance, tolerance, and verifier version.
- The expected value and evidence reference are inputs. This implementation does not prove that the source actually supports the expected value.
- The record is currently an in-memory return value. Persistence, discovery of nested questions, source-anchor validation, cache invalidation, and enforcement in approval or publication remain unimplemented.
- Coverage was not measured. The test project does not declare a coverage collector in its project file. The 80% skill target therefore remains unverified.
- SQL Server, live DeepTutor, PDFs, frontend, and export checks were not run as part of this slice.
