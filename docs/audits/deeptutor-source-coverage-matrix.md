# DeepTutor source coverage matrix

## Source availability

No original Math 9 or Physics 9 PDF is present in `backend/src/TPAI.Tests/Fixtures`. That directory contains synthetic JSON regression fixtures. The previously recorded DeepTutor incident also reports the source staging PDF and manifest were unavailable. The rows below describe test cases only and do not claim coverage of original PDFs or generated production books.

## Synthetic fixture matrix

| Fixture item | Fixture file and pointer | Test-only state | What it exercises | Production coverage conclusion |
|---|---|---|---|---|
| Math 9 linear system givens, solution and substitution | `backend/src/TPAI.Tests/Fixtures/academic-integrity-manifest-cases.json#mathSystem` | `COVERED_SYNTHETIC_FIXTURE` | Preserves equations `2x + 3y = 210`, `3x + 2y = 240`, derived `x + y = 90`, and `x = 60`, `y = 30` in a synthetic source-lines/block set | Unknown. No source hash, page evidence or production mapping is present |
| Physics 9 Ohm's law values and units | `backend/src/TPAI.Tests/Fixtures/academic-integrity-manifest-cases.json#physicsOhm` | `COVERED_SYNTHETIC_FIXTURE` | Preserves `I = 0.2 A`, `R = 40 Ω`, and `U = 8 V` in a synthetic source-lines/block set | Unknown. No source hash, page evidence or production mapping is present |
| Math 9 adult/student ticket exercise | Requested by mission text | `UNAVAILABLE_SOURCE_FIXTURE` | None | Unknown. Do not infer source preservation from the equation values in the separate system fixture |
| Physics 9 exercises A–F | Requested by mission text | `UNAVAILABLE_SOURCE_FIXTURE` | None | Unknown. The Ohm's law fixture is not a substitute for the six exercises |

## State interpretation

`COVERED_SYNTHETIC_FIXTURE` is test data, not a production manifest state and not verified semantic equivalence. `UNAVAILABLE_SOURCE_FIXTURE` means no supplied source-backed fixture was found. No keyword or shingle match is counted as independently verified coverage.

## Machine-readable companion

See [deeptutor-source-coverage-matrix.json](deeptutor-source-coverage-matrix.json). It records the absence of original source hashes and distinguishes regression fixtures from production evidence.
