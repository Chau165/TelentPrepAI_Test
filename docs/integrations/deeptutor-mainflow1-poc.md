# DeepTutor Gate 3 — integration evidence

> Internal end-to-end validation passed for PDF staging, indexing, and draft generation. The public checkout does not contain the internal database, credentials, runtime home, generated documents, or Knowledge Base data; repeat validation with independently provisioned services.

## Pinned source

- Upstream: `https://github.com/HKUDS/DeepTutor.git`
- Snapshot: `1961fbe95a16f03c9e0b79834c4b9344454e42a0` (`v1.7.7`, Apache-2.0); see `docs/vendor-deeptutor-provenance.md`.
- Install from the vendored source using `requirements/full.txt`, then `pip install -e . --no-deps` in a private Python 3.11 virtual environment.
- The pinned DeepTutor CLI defaults to bind `0.0.0.0`; the workspace launcher passes `--host 127.0.0.1` explicitly. Keep service ports private and credentials in process environment or OS-approved secret storage.

## Provider configuration

LLM and embedding providers are configured independently. The tested internal setup used an OpenAI-compatible 9Router endpoint for chat and Ollama with `nomic-embed-text` (768 dimensions) for embeddings. Those providers are examples, not included services; verify availability and model IDs in your own environment.

Configure the `custom` OpenAI-compatible LLM provider with the model ID advertised by your gateway, `api_key_env` naming a process environment variable, and `api_format: openai_chat`. Configure embeddings independently with a supported local or hosted embedding provider. Validate the private setup file using `deeptutor config apply setup.json --check`; do not put credentials in JSON or logs. Preserve any existing DeepTutor runtime home and model catalog.

## Evidence and limitations

- Internal smoke validated the DeepTutor health, Knowledge Base, and Books endpoints; a source PDF was indexed, and the Book Engine generated draft content with source anchors.
- TalentPrep readiness correctly reported unavailable dependencies as blocked. Generated curriculum content remained draft pending human review.
- Question generation remains unsupported by the current DeepTutor REST integration. Long-running generation, browser cancellation, and streaming require independent verification.
- Timing, internal database catalog, source-document hashes, generated content, account identities, and runtime paths are excluded from the public repository.

For a new checkout, configure services using `docs/setup/windows-local.md` and `docs/integrations/9router-deeptutor-local.md`. No SQL Server baseline is included; see `database/README.md`.
