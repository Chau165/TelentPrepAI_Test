"""
Shared LLM helper for text-flavoured block generators.

Avoids subclassing BaseAgent for these tiny calls; instead uses
``deeptutor.services.llm.complete`` directly with a sane default config.
"""

from __future__ import annotations

import contextlib
import contextvars
import json
import os
import time
from collections.abc import Iterator
from dataclasses import dataclass
from pathlib import Path
from typing import Any

from deeptutor.services.llm import (
    clean_thinking_tags,
    get_llm_config,
    get_token_limit_kwargs,
)
from deeptutor.services.llm import (
    complete as llm_complete,
)
from deeptutor.services.llm import (
    stream as llm_stream,
)
from deeptutor.services.llm.structured_retry import (
    json_payload_is_usable,
    retry_reasoning_effort,
)
from deeptutor.services.llm.types import StreamOutcome
from deeptutor.services.prompt.language import append_language_directive
from deeptutor.utils.json_parser import parse_json_response


class RepairLLMBudgetExceeded(RuntimeError):
    """Raised before an outbound LLM HTTP request would exceed repair bounds."""


@dataclass
class RepairLLMUsage:
    max_per_candidate: int = 2
    used: int = 0
    force_max_retries: int | None = 0

    @property
    def remaining(self) -> int:
        return max(0, self.max_per_candidate - self.used)


_ACTIVE_REPAIR_BUDGET: contextvars.ContextVar[RepairLLMUsage | None] = contextvars.ContextVar(
    "deeptutor_active_repair_llm_budget",
    default=None,
)


def _durable_budget_paths() -> tuple[Path, Path, str, int] | None:
    batch_id = os.environ.get("DEEPTUTOR_REPAIR_LLM_BATCH_ID", "").strip()
    raw_max = os.environ.get("DEEPTUTOR_REPAIR_LLM_MAX_REQUESTS", "").strip()
    if not batch_id and not raw_max:
        return None
    if not batch_id or not raw_max:
        raise RepairLLMBudgetExceeded(
            "Repair LLM budget requires both DEEPTUTOR_REPAIR_LLM_BATCH_ID and DEEPTUTOR_REPAIR_LLM_MAX_REQUESTS."
        )
    try:
        limit = int(raw_max)
    except ValueError as exc:
        raise RepairLLMBudgetExceeded("DEEPTUTOR_REPAIR_LLM_MAX_REQUESTS must be an integer.") from exc
    if limit < 0:
        raise RepairLLMBudgetExceeded("DEEPTUTOR_REPAIR_LLM_MAX_REQUESTS must be non-negative.")
    raw_dir = os.environ.get("DEEPTUTOR_REPAIR_LLM_BUDGET_DIR", "").strip()
    if raw_dir:
        directory = Path(raw_dir)
    else:
        local = os.environ.get("LOCALAPPDATA") or str(Path.home())
        directory = Path(local) / "TalentPrepAI" / "staging" / "dispatch-budgets"
    safe_id = "".join(ch for ch in batch_id.lower() if ch.isalnum() or ch in "-_")
    if not safe_id:
        raise RepairLLMBudgetExceeded("DEEPTUTOR_REPAIR_LLM_BATCH_ID is invalid.")
    state_path = directory / f"deeptutor-llm-budget-{safe_id}.json"
    return state_path, Path(str(state_path) + ".lock"), batch_id, limit


def _reserve_durable_repair_llm_slot(block_key: str) -> None:
    cfg = _durable_budget_paths()
    if cfg is None:
        return
    state_path, lock_path, batch_id, limit = cfg
    state_path.parent.mkdir(parents=True, exist_ok=True)
    # Cross-process exclusive lock file (portable across Windows & POSIX).
    deadline = time.monotonic() + 10.0
    fd: int | None = None
    while fd is None:
        try:
            fd = os.open(str(lock_path), os.O_CREAT | os.O_EXCL | os.O_RDWR)
        except FileExistsError:
            if time.monotonic() >= deadline:
                raise RepairLLMBudgetExceeded("Timed out waiting for DeepTutor repair LLM budget lock.")
            time.sleep(0.02)
    try:
        if state_path.exists():
            data = json.loads(state_path.read_text(encoding="utf-8"))
            if data.get("batchId") != batch_id:
                raise RepairLLMBudgetExceeded("DeepTutor repair LLM budget batch ID mismatch.")
            used = int(data.get("used", 0))
            by_target = dict(data.get("byTarget") or {})
        else:
            used = 0
            by_target = {}
        if used >= limit:
            raise RepairLLMBudgetExceeded(
                f"DeepTutor repair LLM batch budget exhausted ({used}/{limit})."
            )
        used += 1
        if block_key:
            by_target[block_key] = int(by_target.get(block_key, 0)) + 1
        tmp = state_path.with_suffix(f".{os.getpid()}.{time.time_ns()}.tmp")
        tmp.write_text(
            json.dumps(
                {
                    "batchId": batch_id,
                    "limit": limit,
                    "used": used,
                    "byTarget": by_target,
                    "updatedAt": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
                },
                ensure_ascii=False,
            ),
            encoding="utf-8",
        )
        os.replace(tmp, state_path)
    finally:
        if fd is not None:
            os.close(fd)
        with contextlib.suppress(OSError):
            lock_path.unlink()


@contextlib.contextmanager
def repair_llm_budget_scope(
    *, max_per_candidate: int = 2, block_key: str = ""
) -> Iterator[RepairLLMUsage]:
    """Scope per-candidate outbound LLM request cap and force max_retries=0."""
    existing = _ACTIVE_REPAIR_BUDGET.get()
    if existing is not None:
        yield existing
        return
    usage = RepairLLMUsage(max_per_candidate=max_per_candidate, used=0, force_max_retries=0)
    token = _ACTIVE_REPAIR_BUDGET.set(usage)
    key_token = _ACTIVE_REPAIR_KEY.set(block_key)
    try:
        yield usage
    finally:
        _ACTIVE_REPAIR_BUDGET.reset(token)
        _ACTIVE_REPAIR_KEY.reset(key_token)


_ACTIVE_REPAIR_KEY: contextvars.ContextVar[str] = contextvars.ContextVar(
    "deeptutor_active_repair_llm_key",
    default="",
)


def _consume_repair_llm_slot() -> int | None:
    usage = _ACTIVE_REPAIR_BUDGET.get()
    if usage is None:
        return None
    if usage.used >= usage.max_per_candidate:
        raise RepairLLMBudgetExceeded(
            f"DeepTutor repair candidate LLM budget exhausted ({usage.used}/{usage.max_per_candidate})."
        )
    _reserve_durable_repair_llm_slot(_ACTIVE_REPAIR_KEY.get())
    usage.used += 1
    return usage.force_max_retries


async def llm_text(
    *,
    user_prompt: str,
    system_prompt: str,
    max_tokens: int = 1200,
    temperature: float = 0.4,
    response_format: dict[str, Any] | None = None,
    language: str | None = None,
    reasoning_effort: str | None = None,
    outcome: StreamOutcome | None = None,
) -> str:
    """Run an LLM completion for a Book block / agent.

    Pass ``language`` (the book's chosen language code, e.g. ``"zh"`` or
    ``"en"``) and the helper appends a strict language directive to the
    system prompt. This is the single chokepoint that prevents the LLM from
    drifting between languages when prompts contain English token names,
    JSON keys, or non-matching source material.
    """
    from deeptutor.book.generation_context import with_workspace_instructions

    system_prompt = with_workspace_instructions(system_prompt)
    if language:
        system_prompt = append_language_directive(system_prompt, language)

    config = get_llm_config()
    model = config.model
    binding = getattr(config, "binding", None) or "openai"
    kwargs: dict[str, Any] = {"temperature": temperature}
    kwargs.update(get_token_limit_kwargs(model, max_tokens))
    if response_format:
        kwargs["response_format"] = response_format
    if reasoning_effort is not None:
        kwargs["reasoning_effort"] = reasoning_effort
    call_kwargs = {
        "prompt": user_prompt,
        "system_prompt": system_prompt,
        "model": model,
        "api_key": config.api_key,
        "base_url": config.base_url,
        "api_version": getattr(config, "api_version", None),
        "binding": binding,
        **kwargs,
    }
    forced_retries = _consume_repair_llm_slot()
    if forced_retries is not None:
        call_kwargs["max_retries"] = forced_retries
    if outcome is None:
        response = await llm_complete(**call_kwargs)
    else:
        chunks = [chunk async for chunk in llm_stream(**call_kwargs, outcome=outcome)]
        response = "".join(chunks)
    return clean_thinking_tags(response, binding, model).strip()


def _normalize_json_payload(data: Any, expected_key: str | None = None) -> dict[str, Any]:
    """Normalize common LLM JSON shapes into an object for block generators."""
    if isinstance(data, dict):
        return data

    if isinstance(data, list):
        if expected_key:
            if len(data) == 1 and isinstance(data[0], dict) and expected_key in data[0]:
                return data[0]
            return {expected_key: data}
        if len(data) == 1 and isinstance(data[0], dict):
            return data[0]

    return {}


def _strip_thinking_preamble(text: str) -> str:
    """Strip model thinking/reasoning preamble before JSON output.

    Some local/Qwen models output reasoning text (e.g. "Here's a thinking
    process:...") even when ``response_format`` is ``json_object``.  The
    reasoning text often contains backtick-quoted JSON templates with `{`
    characters, so finding the *first* ``{`` is wrong.  Instead we find the
    **last** ``{`` in the response — the actual JSON output comes after the
    thinking text, and a top-level JSON object starts with its opening brace.
    """
    if not text:
        return text
    if "{" not in text:
        # No JSON object present (refusal / plain prose) — return as-is so the
        # caller's json-repair fallback can decide, instead of raising here.
        return text
    # Find the last '{' — that's where the actual JSON object starts
    brace = text.rindex("{")
    if brace > 0:
        candidate = text[brace:]
        # Quick check: can json.loads parse it?
        try:
            json.loads(candidate)
            return candidate  # Valid JSON -> use it
        except (json.JSONDecodeError, ValueError):
            pass  # Not valid JSON, fall through to original approach
    # Fallback: try the first '{' with the thinking-heuristic check
    brace = text.index("{")
    if brace > 0:
        before = text[:brace].strip()
        if (
            not before
            or before.lower().startswith(
                ("here", "think", "let me", "ok", "okay", "i will", "first", "note", "so")
            )
            or before.rstrip(".").isdigit()
        ):
            return text[brace:]
    return text


async def llm_json(
    *,
    user_prompt: str,
    system_prompt: str,
    max_tokens: int = 2600,
    temperature: float = 0.4,
    language: str | None = None,
    expected_key: str | None = None,
    reasoning_effort: str | None = None,
) -> dict[str, Any]:
    """Run a structured JSON LLM call with robust parsing and one safe retry.

    Reasoning models can spend the whole response budget on hidden/scratchpad
    tokens and leave the visible JSON object empty. For structured book blocks
    we first honor the configured reasoning mode, then retry once with low
    reasoning effort if the provider stops at the output cap, parsing fails,
    or the expected top-level key is missing
    — the same rule the Book pipeline agents apply via
    :func:`deeptutor.services.llm.structured_retry.json_with_reasoning_retry`.

    A caller that supplies an effort of its own (book reader-facing blocks pass
    ``"none"``) keeps that value on the retry, so a round that was deliberately
    run without thinking cannot silently re-enable it.

    Also strips thinking/reasoning preamble text (common with local models)
    before JSON parsing.
    """

    async def _once(reasoning_effort: str | None) -> dict[str, Any]:
        outcome = StreamOutcome()
        raw = await llm_text(
            user_prompt=user_prompt,
            system_prompt=system_prompt,
            # Floor of 2600: room for thinking + JSON, but let callers raise it.
            max_tokens=max(max_tokens, 2600),
            temperature=temperature,
            language=language,
            reasoning_effort=reasoning_effort,
            outcome=outcome,
        )
        if outcome.truncated:
            return {}
        # First pass: strip thinking preamble (Qwen outputs thinking text
        # even with json_object format), then let parse_json_response handle
        # what remains via its json-repair fallback.
        cleaned = _strip_thinking_preamble(raw)
        parsed = parse_json_response(cleaned, fallback={})
        if parsed:
            return _normalize_json_payload(parsed, expected_key=expected_key)
        # Second pass: if stripping failed, feed the raw response to
        # parse_json_response — json-repair may extract JSON from mixed text.
        recovered = parse_json_response(raw, fallback={})
        return _normalize_json_payload(recovered, expected_key=expected_key)

    data = await _once(reasoning_effort)
    if json_payload_is_usable(data, expected_key):
        return data

    active_budget = _ACTIVE_REPAIR_BUDGET.get()
    if active_budget is not None and active_budget.remaining <= 0:
        return data

    retry_effort = retry_reasoning_effort() if reasoning_effort is None else reasoning_effort
    retry_data = await _once(retry_effort)
    if json_payload_is_usable(retry_data, expected_key):
        retry_data.setdefault("_metadata", {})["reasoning_retry"] = retry_effort
        return retry_data
    return data or retry_data


__all__ = [
    "RepairLLMBudgetExceeded",
    "RepairLLMUsage",
    "llm_json",
    "llm_text",
    "repair_llm_budget_scope",
]
