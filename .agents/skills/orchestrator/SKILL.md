---
name: orchestrator
description: Chỉ chạy khi yêu cầu hiện tại gọi trực tiếp `$orchestrator`. Astra điều tra và lập kế hoạch, Luna triển khai và chạy test, sau đó Astra review độc lập.
---

# Astra to Luna Orchestrator

Use this workflow only when the current user request explicitly invokes `$orchestrator`. Otherwise follow the repository's normal single-agent policy. Do not infer authorization from an earlier request or worker thread.

## Step 1 — Astra investigates

- Analyze the request and inspect the relevant source and tests.
- Reproduce the issue when practical.
- Establish the root cause from observed evidence.
- Assess impact and regression risks.
- Do not delegate root-cause investigation to Luna before Astra has a clear implementation plan.

## Step 2 — Astra plans

Write a concise plan containing:

- Task ID
- Root cause
- Target files
- Required changes
- Constraints
- Acceptance criteria
- Required tests
- Expected behavior

## Step 3 — Luna implements

Use the native Codex subagent mechanism to assign implementation to the custom agent `luna_fixer`. Send the plan and only the context needed for its target files. Do not claim Luna ran unless an actual worker thread was created and returned results.

Luna must implement the plan, add or update tests, run relevant tests, and return the actual outcomes in the worker report format defined by `luna_fixer`.

## Step 4 — Astra reviews

Independently inspect the Git diff and review correctness, architecture compatibility, test evidence, regressions, edge cases, and every acceptance criterion. Run additional relevant tests when useful and permitted.

## Step 5 — Decide

- **PASS** — Stop and report the result.
- **FAIL** — State the exact remaining issue and send concrete feedback to Luna.
- **BLOCKED** — Stop and report the blocker without presenting unverified work as complete.

## Step 6 — Bound implementation rounds

Allow at most four total implementation-and-review rounds. Round 1 is the initial implementation. Stop immediately after a PASS. If round 4 still fails, report the remaining findings. If the same issue persists after two rounds, reassess the root cause or proposed fix before continuing.

## Worker lifecycle and context

- Keep at most one Luna worker active.
- Reuse its thread for review feedback when Codex supports it. Keep its thread reference and do not send another task while it is still running.
- Create a replacement only when the prior worker cannot continue and no worker remains active. The four-round limit applies across worker changes.
- Pass only the relevant plan and context. Do not reread the whole repository or repeat expensive tests without a reason.
- Return concise findings and test evidence instead of raw logs.
- Do not commit, push, merge, deploy, run migrations, alter real data or credentials, or call cost-incurring external APIs without explicit authorization.
