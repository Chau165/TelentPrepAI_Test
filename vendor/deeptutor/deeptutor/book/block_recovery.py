"""Targeted Partial-Block Recovery & Typed Block Payload Validation (P0-C).

Guarantees:
- Empty/malformed payloads never masquerade as READY blocks.
- Retries target ONLY failed blocks; READY blocks remain content-hash identical.
- Every attempt is bounded and recorded in append-only JSONL (`recovery-attempts.jsonl`).
- Exhaustion leaves the block ERROR and page PARTIAL (never silent empty fallback).
"""
from __future__ import annotations

import hashlib
import json
import pathlib
import time
from datetime import datetime, timezone
from typing import Any, Awaitable, Callable

from .integrity import interactive_safety
from .models import Block, BlockStatus, BlockType, Page, PageStatus


def block_content_hash(block: Block | dict[str, Any]) -> str:
    """Deterministic SHA-256 of block type, status, and canonical payload."""
    if isinstance(block, dict):
        btype = str(block.get("type") or "")
        status = str(block.get("status") or "")
        payload = block.get("payload") or {}
    else:
        btype = block.type.value
        status = block.status.value
        payload = block.payload or {}
    canon = json.dumps({"type": btype, "status": status, "payload": payload}, ensure_ascii=False, sort_keys=True, default=str)
    return hashlib.sha256(canon.encode("utf-8")).hexdigest()


def validate_block_payload(
    block_type: BlockType | str,
    payload: Any,
    params: dict[str, Any] | None = None,
) -> tuple[bool, list[str]]:
    """Strict per-block-type structural schema validator."""
    kind = block_type.value if isinstance(block_type, BlockType) else str(block_type or "").strip().casefold()
    errors: list[str] = []
    if not isinstance(payload, dict) or not payload:
        return False, [f"{kind}: payload rỗng hoặc không phải object."]

    if kind == "text":
        text = str(payload.get("body") or payload.get("markdown") or payload.get("content") or payload.get("text") or "").strip()
        if not text:
            errors.append("text: thiếu body/markdown/content.")

    elif kind == "section":
        subs = payload.get("subsections")
        if not isinstance(subs, list) or not subs:
            errors.append("section: thiếu subsections.")
        else:
            for i, sub in enumerate(subs):
                if not isinstance(sub, dict) or not str(sub.get("heading") or "").strip() or not str(sub.get("body") or "").strip():
                    errors.append(f"section: subsection[{i}] thiếu heading hoặc body.")

    elif kind == "quiz":
        qs = payload.get("questions")
        if not isinstance(qs, list) or not qs:
            errors.append("quiz: danh sách questions rỗng.")
        else:
            for i, q in enumerate(qs):
                if not isinstance(q, dict) or not str(q.get("question") or "").strip() or not str(q.get("correct_answer") or "").strip():
                    errors.append(f"quiz: question[{i}] thiếu đề hoặc đáp án.")

    elif kind == "flash_cards":
        cards = payload.get("cards")
        if not isinstance(cards, list) or not cards:
            errors.append("flash_cards: danh sách cards rỗng.")
        else:
            min_cards = int((params or {}).get("min_cards") or 1)
            valid_cards = 0
            for i, c in enumerate(cards):
                if not isinstance(c, dict) or not str(c.get("front") or "").strip() or not str(c.get("back") or "").strip():
                    errors.append(f"flash_cards: card[{i}] thiếu front hoặc back.")
                else:
                    valid_cards += 1
            if valid_cards < min_cards:
                errors.append(f"flash_cards: chỉ có {valid_cards} thẻ hợp lệ (< min_cards={min_cards}).")

    elif kind == "callout":
        body = str(payload.get("body") or payload.get("content") or payload.get("markdown") or "").strip()
        if not body:
            errors.append("callout: body rỗng.")

    elif kind in ("figure", "interactive", "animation"):
        rt = str(payload.get("render_type") or ("html" if kind == "interactive" else "svg"))
        code = payload.get("code")
        content = code.get("content", "") if isinstance(code, dict) else (code if isinstance(code, str) else str(payload.get("mermaid") or ""))
        if kind == "animation" and not content and payload.get("frames"):
            pass
        else:
            ok, reasons = interactive_safety(content, rt)
            if not ok:
                errors.extend(f"{kind}: {r}" for r in reasons)

    elif kind == "concept_graph":
        nodes = payload.get("nodes")
        edges = payload.get("edges")
        if not isinstance(nodes, list) or not nodes:
            errors.append("concept_graph: thiếu nodes.")
        else:
            ids = {str(n.get("id") or "") for n in nodes if isinstance(n, dict) and n.get("id")}
            if isinstance(edges, list):
                for i, e in enumerate(edges):
                    if not isinstance(e, dict):
                        errors.append(f"concept_graph: edge[{i}] không hợp lệ.")
                        continue
                    src = str(e.get("src") or e.get("from") or e.get("source") or "")
                    dst = str(e.get("dst") or e.get("to") or e.get("target") or "")
                    if src and src not in ids or dst and dst not in ids:
                        errors.append(f"concept_graph: edge[{i}] trỏ node không tồn tại ({src!r}->{dst!r}).")

    elif kind == "timeline":
        events = payload.get("events") or payload.get("items")
        if not isinstance(events, list) or not events:
            errors.append("timeline: danh sách events rỗng.")

    elif kind == "code":
        code = payload.get("code")
        content = code.get("content", "") if isinstance(code, dict) else str(code or payload.get("content") or "")
        if not content.strip():
            errors.append("code: nội dung mã rỗng.")

    return (not errors), errors


class RecoveryLedger:
    """Append-only JSONL ledger recording every targeted block recovery attempt."""

    def __init__(self, path: pathlib.Path | str) -> None:
        self.path = pathlib.Path(path)

    def append(self, entry: dict[str, Any]) -> None:
        self.path.parent.mkdir(parents=True, exist_ok=True)
        record = {"ts_utc": datetime.now(timezone.utc).isoformat(), **entry}
        with self.path.open("a", encoding="utf-8") as fh:
            fh.write(json.dumps(record, ensure_ascii=False, default=str) + "\n")

    def read_all(self) -> list[dict[str, Any]]:
        if not self.path.is_file():
            return []
        rows: list[dict[str, Any]] = []
        for line in self.path.read_text(encoding="utf-8").splitlines():
            if line.strip():
                rows.append(json.loads(line))
        return rows


def _prompt_hash(block: Block, attempt: int, hint: str) -> str:
    body = json.dumps(
        {"block_id": block.id, "type": block.type.value, "params": block.params, "attempt": attempt, "hint": hint},
        ensure_ascii=False,
        sort_keys=True,
        default=str,
    )
    return hashlib.sha256(body.encode("utf-8")).hexdigest()


def _finalize_page(page: Page) -> None:
    if not page.blocks:
        page.status = PageStatus.ERROR
        page.error = "No blocks were planned for this page."
        return
    ready = sum(1 for b in page.blocks if b.status == BlockStatus.READY)
    errored = sum(1 for b in page.blocks if b.status == BlockStatus.ERROR)
    if ready == len(page.blocks):
        page.status = PageStatus.READY
        page.error = ""
    elif ready == 0:
        page.status = PageStatus.ERROR
        page.error = f"All {errored} blocks failed to generate."
    else:
        page.status = PageStatus.PARTIAL
        page.error = f"{errored}/{len(page.blocks)} blocks failed."


async def recover_page_blocks(
    page: Page,
    runner: Callable[[Block, int, str], Awaitable[None]],
    *,
    ledger: RecoveryLedger | None = None,
    book_id: str = "",
    max_attempts: int = 2,
    budget_seconds: float = 120.0,
    model_version: str = "configured-default",
    on_save: Callable[[Page], None] | None = None,
) -> dict[str, Any]:
    """Retry ONLY non-READY blocks on *page* with bounded attempts and strict validation.

    READY blocks are never invoked or mutated (verified via content-hash snapshot).
    """
    ready_hashes = {b.id: block_content_hash(b) for b in page.blocks if b.status == BlockStatus.READY}
    recovered: list[str] = []
    exhausted: list[str] = []
    skipped_ready: list[str] = list(ready_hashes.keys())
    started = time.monotonic()

    for block in page.blocks:
        if block.status == BlockStatus.READY:
            continue
        before_hash = block_content_hash(block)
        success = False
        for attempt in range(max(1, int(max_attempts))):
            if (time.monotonic() - started) > budget_seconds:
                block.status = BlockStatus.ERROR
                block.error = f"Recovery budget exhausted ({budget_seconds}s)."
                if ledger:
                    ledger.append({
                        "book_id": book_id, "page_id": page.id, "block_id": block.id, "block_type": block.type.value,
                        "attempt": attempt + 1, "max_attempts": max_attempts, "before_hash": before_hash,
                        "after_hash": block_content_hash(block), "prompt_hash": _prompt_hash(block, attempt, ""),
                        "model_version": model_version, "failure_kind": "budget_exhausted",
                        "failure_reason": block.error, "validation_ok": False, "validation_errors": [block.error],
                        "outcome": "EXHAUSTED",
                    })
                break

            hint = (
                f"Targeted recovery attempt {attempt + 1}/{max_attempts} for {block.type.value}. "
                f"Previous failure: {block.error or 'invalid payload'}. "
                "Return non-empty, schema-valid JSON strictly grounded in the chapter source."
            )
            block.params["_recovery_hint"] = hint
            phash = _prompt_hash(block, attempt, hint)
            try:
                await runner(block, attempt, hint)
            except Exception as exc:  # noqa: BLE001
                block.status = BlockStatus.ERROR
                block.error = str(exc)

            ok, v_errors = (
                validate_block_payload(block.type, block.payload, block.params)
                if block.status == BlockStatus.READY
                else (False, [block.error or "generator returned non-READY"])
            )
            if not ok and block.status == BlockStatus.READY:
                block.status = BlockStatus.ERROR
                block.error = "; ".join(v_errors)

            after_hash = block_content_hash(block)
            outcome = "RECOVERED" if ok else ("EXHAUSTED" if attempt == max_attempts - 1 else "RETRYING")
            if ledger:
                ledger.append({
                    "book_id": book_id, "page_id": page.id, "block_id": block.id, "block_type": block.type.value,
                    "attempt": attempt + 1, "max_attempts": max_attempts, "before_hash": before_hash,
                    "after_hash": after_hash, "prompt_hash": phash, "model_version": model_version,
                    "failure_kind": "" if ok else str(((block.metadata or {}).get("failure") or {}).get("kind") or "invalid_payload"),
                    "failure_reason": "" if ok else block.error,
                    "validation_ok": ok, "validation_errors": v_errors,
                    "outcome": outcome,
                })
            if on_save:
                on_save(page)
            if ok:
                block.params.pop("_recovery_hint", None)
                block.metadata["recovery_attempts"] = attempt + 1
                recovered.append(block.id)
                success = True
                break
        if not success:
            exhausted.append(block.id)

    # Assert previously READY blocks were untouched
    for b in page.blocks:
        if b.id in ready_hashes and block_content_hash(b) != ready_hashes[b.id]:
            raise RuntimeError(f"Recovery mutated previously READY block {b.id}.")

    _finalize_page(page)
    if on_save:
        on_save(page)
    return {
        "page_id": page.id,
        "page_status": page.status.value,
        "skipped_ready": skipped_ready,
        "recovered": recovered,
        "exhausted": exhausted,
    }


__all__ = [
    "RecoveryLedger",
    "block_content_hash",
    "recover_page_blocks",
    "validate_block_payload",
]
