# Academic verification and provenance architecture

## Status

This document separates the current bounded numeric comparator from the target end-to-end pipeline requested for TalentPrep and DeepTutor. The current code is not a complete academic verification system and is not wired to draft approval or publication.

## Trust boundaries

1. **Source ingestion** retains the original file hash, source ID, PDF page index and printed label, extraction method, text spans, and optional bounding boxes. A local Knowledge Base name alone is not source provenance.
2. **Generation** emits content and structured blocks with stable item IDs, source references, provider/model version, and a provenance type. Generated content stays separate from verification records.
3. **Canonical content** discovers every assessable item, including each nested question, option, answer key, worked step, formula, numeric value, unit, source fact, example, visual label, and claim. Discovery count is recorded before checks begin.
4. **Verification** creates one typed record per discovered item. Methods return only what they actually checked. Deterministic results and semantic human review remain distinct.
5. **Policy** computes subject/chapter/page/question counts from the full discovery set. A missing record is unverified. Critical errors or required unverified items block automatic approval and publication. Any permitted override is explicit, role-authorized, reasoned, timestamped, and auditable.
6. **Persistence and edits** associate verification records with stable item IDs and normalized content hashes. An edit changes the hash and invalidates a prior result. The record identifies verifier method and version.
7. **Review and export** expose evidence and provenance separately from generated text. Exported previews use the same renderer policy as the frontend and omit private PDFs by default.

## Verification record contract

The target persisted record should include a durable item ID, item type, subject, source document ID and hash, source page/span when applicable, content hash, verifier method and version, evidence pointers, status, severity, confidence, timestamp, and reviewer identity when a human decision is involved.

Statuses are `VERIFIED`, `INCORRECT`, `UNSUPPORTED`, `INCONCLUSIVE`, `NEEDS_HUMAN_REVIEW`, and `NOT_APPLICABLE`. No default or empty value means verified. A provider's `SUPPORTED` response is review input and does not itself prove an arithmetic result.

## Implemented numeric slice

`AcademicVerificationEngine` currently accepts a stable item ID, item type, subject, claim text, explicit claimed and expected decimal values, units, evidence reference, provenance type, and tolerance. It uses invariant-culture `decimal.TryParse`, performs no expression evaluation, and records a SHA-256 content hash that includes the verifier version. It returns `NEEDS_HUMAN_REVIEW` for non-numeric item types or missing evidence. It returns `INCONCLUSIVE` for values that are not supported decimal strings and `INCORRECT` for value or unit mismatch.

The supplied expected value and evidence reference remain caller inputs. The engine does not establish that a cited page exists or that the page supports the expected value. Results are not yet persisted and are not consumed by `LessonQuality` or `BlueprintApply`.

## Persistence recommendation

The current academic flow stores revisions as JSON history. A serialized property could provide an additive compatibility bridge, but it would not by itself provide append-only audit guarantees, indexed subject/chapter/page coverage counts, or safe concurrent verification updates. The target should use a SQL Server verification table with unique item/hash/verifier keys, append-only result records, source-document foreign identity, and an audit event for overrides. A reversible additive migration must be reviewed against the actual deployment schema before execution. No migration was created or run in this task.

## Provenance rules

- `SOURCE_EXACT` requires normalized exact content identity with source text.
- `SOURCE_ADAPTED` requires a source mapping and explicit transformation evidence. A textual overlap is only a candidate signal.
- `AI_ADDED` remains visibly labeled and must not inherit a source citation merely because an adjacent block has an anchor.
- `TEACHER_AUTHORED` records an authenticated author identity and edit history.
- `UNKNOWN` remains unresolved and cannot be silently upgraded.

The current `BlueprintBook.ClassifyProvenanceOrigin` now rejects anchor presence alone when the snippet is unrelated. Textual containment is still heuristic and cannot independently establish semantic support.

## Rollout and observability

The target feature flags from the mission are `AcademicVerificationV2`, `StrictSourceCoverage`, `VerifiedSourceAnchors`, `StructuredVisualBlocks`, and `PrerequisiteDagValidation`. Safe rollout should begin with shadow evaluation against a human-reviewed corpus, then expose diagnostics, then enforce gates by subject and source cohort. Metrics should record discovered, verified, incorrect, unsupported, inconclusive, and human-review counts by subject, chapter, page and question, along with verifier version, content hash, elapsed time, timeout and retry state. Raw private source excerpts must not be placed in general logs.

## Open implementation work

- Discover and persist nested assessable items and denominator counts.
- Validate anchors against immutable source hashes, page spans and source text.
- Independently verify equations, systems, solution domains, answer options, distractor uniqueness, units and physics assumptions.
- Keep human semantic decisions advisory and auditable without converting them to a deterministic proof.
- Integrate fail-closed policy into approval and publication, including clear, permitted override behavior.
- Add cache invalidation, retry limits, feature flags, historical-data compatibility, API and UI workflows, and export parity checks.
- Validate every layer with source-backed Math 9 and Physics 9 fixtures when originals become available.
