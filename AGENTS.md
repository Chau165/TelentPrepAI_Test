# Project Agent Policy

## Default behavior

- Operate in Single-Agent Mode by default.
- Do not spawn, resume, message, or delegate to subagents unless the current user request explicitly invokes `$orchestrator`.
- Do not implicitly activate the orchestrator skill or delegate merely because a task is difficult or large.
- Without `$orchestrator`, the main agent handles analysis, implementation, tests, and review directly.
- A prior orchestrator request does not authorize delegation in a later request. A worker must not continue after its task ends.

## Explicit orchestrator behavior

- When the current request explicitly invokes `$orchestrator`, follow `.agents/skills/orchestrator/SKILL.md`.
- Astra investigates and plans before delegating implementation to `luna_fixer`.
- Astra independently reviews the returned changes and enforces the four-round limit.

## Runtime boundary

Project configuration enables multi-agent tools so the explicit orchestrator workflow can use them. These instructions and the skill's invocation policy guide when to delegate, but they cannot remove tools from a session where multi-agent is enabled. They do not dynamically change `features.multi_agent`.

On this machine, Codex CLI 0.167.0 cannot parse the existing user-level `features.rmcp_client` setting. Its `--ignore-user-config` option is available for `codex exec`, not the interactive top-level command. The strict single-agent smoke command below uses a session-only trust override and does not modify global settings.

For a strict single-agent one-shot task, run from this repository with:

```powershell
codex exec --ignore-user-config --strict-config -c 'projects."P:\\TelentPrepAI_Test".trust_level="trusted"' --disable multi_agent -c 'agents.enabled=false' --sandbox read-only "Summarize the relevant project instructions."
```

For an orchestrator session, start a separate Codex Desktop session from this trusted repository and invoke `$orchestrator` there. Desktop sessions load project configuration at session start. The project configuration enables multi-agent tools for that session, while the skill and repository policy require an explicit invocation. They do not provide a per-chat hard-disable. The interactive CLI remains blocked by the existing global configuration error until that separate issue is resolved.

## Owner primary runtime policy

- Application UAT uses the owner's primary database `TalentPrepAI_Review_3NF`, actual TalentPrepAI backend/frontend, and the existing DeepTutor, 9Router, Ollama, embedding, and authentication runtimes.
- Do not create or use database clones, duplicate application/DeepTutor runtimes, synthetic owner data, destructive SQL harnesses, resets, or fixture cleanup for UAT. Safe forward migrations require a verified backup and explicit precondition/data-integrity checks.
- Preserve existing owner files and runtime data. Never print credentials or connection strings.
