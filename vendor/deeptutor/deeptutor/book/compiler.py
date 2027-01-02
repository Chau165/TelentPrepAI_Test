"""
BookCompiler
============

Drives the per-page block-generation pipeline.

Responsibilities
----------------
1. Plan a page (call :class:`PagePlanner`) if it has no blocks yet.
2. For each block, look up the right :class:`BlockGenerator` and run it.
3. Persist the page after every block (atomic incremental progress).
4. Emit fine-grained ``BookStream`` events so the frontend can stream
   blocks as they become ready.
5. Aggregate page status (READY / PARTIAL / ERROR).

The compiler is intentionally isolated from the orchestrator (``BookEngine``)
so it can be reused by background workers, recovery flows, and ad-hoc
re-generation requests.
"""

from __future__ import annotations

import asyncio
from dataclasses import dataclass
import logging
import time

from .agents.page_planner import SectionArchitect
from .blocks.base import BlockContext, get_block_registry
from .blocks.text import generate_bridge_text
from .models import (
    Block,
    BlockStatus,
    BlockType,
    Chapter,
    ExplorationReport,
    Page,
    PageStatus,
)
from .storage import BookStorage, get_book_storage
from .streaming import STAGE_BLOCK, STAGE_COMPILATION, STAGE_PAGE_PLAN, BookStream

logger = logging.getLogger(__name__)


# Failure kinds (from ``blocks.base._classify_failure``) that say something is
# wrong with the *provider account* rather than with this particular block —
# a bad API key, an exhausted quota, an outage. One is worth retrying; a page
# made entirely of them means the next page will fail the same way.
SYSTEMIC_FAILURE_KINDS = frozenset({"rate_limit", "provider_error", "timeout"})


def _parse_allowed_block_types(values: object) -> set[BlockType] | None:
    if not isinstance(values, list):
        return None
    parsed: set[BlockType] = set()
    for value in values:
        if isinstance(value, BlockType):
            parsed.add(value)
            continue
        if not isinstance(value, str):
            continue
        try:
            parsed.add(BlockType(value.strip().lower()))
        except ValueError:
            continue
    return parsed or None


def systemic_failure_reason(page: Page) -> str:
    """Why *page* looks like a provider/account failure — ``""`` if it doesn't.

    Lets the engine's breaker tell "this chapter didn't work" apart from
    "nothing is going to work until the user fixes their setup", and hands back
    a reason concrete enough to show the reader ("rate_limit: 429 …") instead
    of a bare page-level tally.
    """
    failed = [b for b in page.blocks if b.status == BlockStatus.ERROR]
    if not failed:
        return ""

    systemic = [
        b
        for b in failed
        if str((b.metadata or {}).get("failure", {}).get("kind", "")) in SYSTEMIC_FAILURE_KINDS
    ]
    # A single flaky block is normal; a page that is *mostly* provider errors
    # means the next page will hit the same wall.
    if len(systemic) * 2 < len(failed):
        return ""

    failure = (systemic[0].metadata or {}).get("failure", {})
    kind = str(failure.get("kind") or "provider_error")
    message = str(failure.get("message") or "").strip()
    return f"{kind}: {message}" if message else kind


@dataclass
class CompilerOptions:
    """Knobs that influence how a page is compiled."""

    phase: int = 1
    """1 → only emit text/callout/quiz blocks (Phase 1 substitution)."""

    rag_enabled: bool = True
    """Whether block generators may call the RAG tool."""

    block_concurrency: int = 1
    """Maximum number of blocks generated in parallel for a single page.

    Phase 1 uses sequential (1) for predictable streaming order; later phases
    can crank this up for faster compilation.
    """

    persist_after_each_block: bool = True
    """Save the page JSON to disk after every block completes."""

    architect_llm_enabled: bool = True
    """When True, ``SectionArchitect`` may use the LLM layer to plan blocks."""

    block_retry_attempts: int = 2
    """Extra attempts for a block whose failure metadata says ``retryable``.

    Transient provider hiccups (a 429, a stalled response) are the single most
    common reason a block dies, and one backed-off retry recovers most of them
    — the difference between a chapter with a hole in it and a whole one.
    """

    block_retry_backoff_seconds: float = 2.0
    """Base delay before a retry; doubles per attempt."""


class BookCompiler:
    """Compile a single page (or list of pages) end-to-end."""

    def __init__(
        self,
        *,
        storage: BookStorage | None = None,
        options: CompilerOptions | None = None,
    ) -> None:
        self.storage = storage or get_book_storage()
        self.options = options or CompilerOptions()
        self.registry = get_block_registry()
        self.architect = SectionArchitect(
            phase=self.options.phase,
            llm_enabled=self.options.architect_llm_enabled,
        )

    # ── Public API ───────────────────────────────────────────────────────

    async def compile_page(
        self,
        *,
        book_id: str,
        chapter: Chapter,
        page: Page,
        stream: BookStream,
        knowledge_bases: list[str] | None = None,
        language: str = "en",
        depth: str | None = None,
        exploration: ExplorationReport | None = None,
    ) -> Page:
        """Plan (if needed) and generate every block on *page*."""
        if page.taxonomy is None:
            page.taxonomy = chapter.taxonomy
        await stream.book_event(
            "page_compile_started",
            {
                "page_id": page.id,
                "chapter_id": chapter.id,
                "title": page.title,
                # A resumed compile skips blocks that are already READY and a
                # forced recompile resets every generated block. Tell the
                # client where the run starts so its live counter is seeded
                # rather than continuing the previous run's numerator.
                "block_count": len(page.blocks),
                "ready_block_count": sum(
                    1 for block in page.blocks if block.status == BlockStatus.READY
                ),
            },
            stage=STAGE_COMPILATION,
        )

        # Lazy-load the exploration report from disk if the caller didn't pass
        # one in. This keeps the compiler usable from background workers.
        if exploration is None:
            try:
                exploration = self.storage.load_exploration(book_id)
            except Exception as exc:  # noqa: BLE001
                logger.debug(f"load_exploration({book_id}) skipped: {exc}")

        await self._plan_if_needed(
            book_id,
            chapter,
            page,
            stream,
            language=language,
            depth=depth,
            exploration=exploration,
        )

        page.status = PageStatus.GENERATING
        page.updated_at = time.time()
        self.storage.save_page(page)

        ctx_factory = lambda block: BlockContext(  # noqa: E731
            book_id=book_id,
            chapter=chapter,
            page=page,
            block=block,
            language=language,
            knowledge_bases=knowledge_bases or [],
            rag_enabled=self.options.rag_enabled,
            exploration=exploration,
        )

        sem = asyncio.Semaphore(max(1, self.options.block_concurrency))

        async def _run(block: Block, prev: Block | None) -> None:
            async with sem:
                await self._generate_block(
                    book_id,
                    page,
                    block,
                    ctx_factory(block),
                    stream,
                    chapter=chapter,
                    language=language,
                    previous_block=prev,
                )

        # Sequential keeps streaming order; concurrent if requested.
        if self.options.block_concurrency <= 1:
            prev: Block | None = None
            for block in page.blocks:
                if block.status == BlockStatus.READY:
                    prev = block
                    continue
                await _run(block, prev)
                prev = block
        else:
            # Concurrent path uses planning order to derive prev pointers.
            pending: list[tuple[Block, Block | None]] = []
            prev = None
            for block in page.blocks:
                if block.status != BlockStatus.READY:
                    pending.append((block, prev))
                prev = block
            await asyncio.gather(*(_run(b, p) for b, p in pending))

        self._finalize_page_status(page)
        page.updated_at = time.time()
        self.storage.save_page(page)
        self.storage.append_log(
            book_id,
            f"page {page.id} → {page.status.value} "
            f"({sum(1 for b in page.blocks if b.status == BlockStatus.READY)}/{len(page.blocks)} blocks ready)",
            op="compile_page",
        )

        await stream.book_event(
            "page_compiled",
            {
                "page_id": page.id,
                "chapter_id": chapter.id,
                "status": page.status.value,
                "blocks": [
                    {"id": b.id, "type": b.type.value, "status": b.status.value}
                    for b in page.blocks
                ],
            },
            stage=STAGE_COMPILATION,
        )
        return page

    # ── Block-level helpers ──────────────────────────────────────────────

    async def _generate_block(
        self,
        book_id: str,
        page: Page,
        block: Block,
        ctx: BlockContext,
        stream: BookStream,
        *,
        chapter: Chapter,
        language: str,
        previous_block: Block | None,
    ) -> None:
        await stream.book_event(
            "block_started",
            {
                "page_id": page.id,
                "block_id": block.id,
                "block_type": block.type.value,
            },
            stage=STAGE_BLOCK,
        )

        generator = self.registry.get(block.type)
        if generator is None:
            block.status = BlockStatus.ERROR
            block.error = f"No generator registered for block type {block.type.value}"
            logger.warning(block.error)
        else:
            await self._generate_with_retry(generator, ctx, block)

        if block.status == BlockStatus.READY:
            await self._attach_bridge_text(
                block, chapter=chapter, previous_block=previous_block, language=language
            )

        block.updated_at = time.time()

        if self.options.persist_after_each_block:
            self.storage.save_page(page)

        kind = "block_ready" if block.status == BlockStatus.READY else "block_error"
        await stream.book_event(
            kind,
            {
                "page_id": page.id,
                "block_id": block.id,
                "block_type": block.type.value,
                "status": block.status.value,
                "error": block.error,
                "failure": block.metadata.get("failure") if block.metadata else None,
                "payload_keys": list(block.payload.keys()),
            },
            stage=STAGE_BLOCK,
        )

    async def _generate_with_retry(self, generator, ctx: BlockContext, block: Block) -> None:
        """Run *generator*, validate payload schema, and retry boundedly on failure."""
        from .block_recovery import RecoveryLedger, block_content_hash, validate_block_payload

        attempts = max(0, self.options.block_retry_attempts) + 1
        ledger: RecoveryLedger | None = None
        if hasattr(self.storage, "book_dir"):
            try:
                ledger = RecoveryLedger(self.storage.book_dir(ctx.book_id) / "recovery-attempts.jsonl")
            except Exception:  # noqa: BLE001
                ledger = None

        for attempt in range(attempts):
            before_hash = block_content_hash(block)
            if attempt > 0:
                block.params["_recovery_hint"] = (
                    f"Retry {attempt}/{attempts - 1} for {block.type.value}. "
                    f"Previous error: {block.error or 'invalid payload'}. "
                    "Return non-empty, schema-valid output grounded in the assigned source items."
                )
            t0 = time.time()
            await generator.generate(ctx)
            block.metadata.setdefault("generation_ms", int((time.time() - t0) * 1000))

            if block.status == BlockStatus.READY:
                ok, v_errors = validate_block_payload(block.type, block.payload, block.params)
                if not ok:
                    block.status = BlockStatus.ERROR
                    block.error = "; ".join(v_errors)
                    block.metadata["failure"] = {
                        "kind": "invalid_payload",
                        "message": block.error,
                        "retryable": True,
                        "source": "validate_block_payload",
                    }

            after_hash = block_content_hash(block)
            if block.status != BlockStatus.ERROR:
                block.params.pop("_recovery_hint", None)
                if attempt > 0 and ledger:
                    ledger.append({
                        "book_id": ctx.book_id, "page_id": ctx.page.id, "block_id": block.id,
                        "block_type": block.type.value, "attempt": attempt + 1, "max_attempts": attempts,
                        "before_hash": before_hash, "after_hash": after_hash,
                        "failure_kind": "", "failure_reason": "", "validation_ok": True,
                        "validation_errors": [], "outcome": "RECOVERED",
                    })
                return

            failure = (block.metadata or {}).get("failure") or {}
            exhausted = (not failure.get("retryable")) or (attempt == attempts - 1)
            if ledger:
                ledger.append({
                    "book_id": ctx.book_id, "page_id": ctx.page.id, "block_id": block.id,
                    "block_type": block.type.value, "attempt": attempt + 1, "max_attempts": attempts,
                    "before_hash": before_hash, "after_hash": after_hash,
                    "failure_kind": str(failure.get("kind") or "error"),
                    "failure_reason": block.error, "validation_ok": False,
                    "validation_errors": [block.error],
                    "outcome": "EXHAUSTED" if exhausted else "RETRYING",
                })
            if exhausted:
                block.params.pop("_recovery_hint", None)
                return

            delay = self.options.block_retry_backoff_seconds * (2**attempt)
            logger.info(
                f"block {block.id} ({block.type.value}) failed with "
                f"{failure.get('kind')}; retrying in {delay:.1f}s"
            )
            await asyncio.sleep(delay)
            block.metadata["retry_attempts"] = attempt + 1

    async def recover_failed_blocks(
        self,
        *,
        book_id: str,
        chapter: Chapter,
        page: Page,
        knowledge_bases: list[str] | None = None,
        language: str = "en",
        exploration: ExplorationReport | None = None,
        max_attempts: int = 2,
    ) -> dict[str, Any]:
        """Targeted idempotent recovery for ONLY non-READY blocks on *page*."""
        from .block_recovery import RecoveryLedger, recover_page_blocks

        ledger: RecoveryLedger | None = None
        if hasattr(self.storage, "book_dir"):
            try:
                ledger = RecoveryLedger(self.storage.book_dir(book_id) / "recovery-attempts.jsonl")
            except Exception:  # noqa: BLE001
                ledger = None

        async def _runner(blk: Block, _attempt: int, _hint: str) -> None:
            gen = self.registry.get(blk.type)
            if gen is None:
                blk.status = BlockStatus.ERROR
                blk.error = f"No generator registered for {blk.type.value}"
                return
            ctx = BlockContext(
                book_id=book_id,
                chapter=chapter,
                page=page,
                block=blk,
                language=language,
                knowledge_bases=knowledge_bases or [],
                rag_enabled=self.options.rag_enabled,
                exploration=exploration,
            )
            await gen.generate(ctx)

        return await recover_page_blocks(
            page,
            _runner,
            ledger=ledger,
            book_id=book_id,
            max_attempts=max_attempts,
            on_save=self.storage.save_page,
        )

    # ── Bridge text attachment ─────────────────────────────────────────

    @staticmethod
    def _summarize_block_for_bridge(block: Block | None, chapter_title: str) -> str:
        """Build a compact, truthful summary of an actual generated block for bridge grounding."""
        if block is None:
            return "(none)"
        btype = block.type.value
        payload = block.payload if isinstance(block.payload, dict) else {}
        parts: list[str] = []
        if btype == "figure":
            parts.append("[INTERNAL FIGURE — NOT an original PDF figure]")
            desc = str(payload.get("description") or payload.get("caption") or "").strip()
            if desc:
                parts.append(desc[:140])
        elif btype == "interactive":
            parts.append("[INTERNAL INTERACTIVE]")
            title = str(payload.get("title") or payload.get("description") or "").strip()
            if title:
                parts.append(title[:140])
        elif btype == "quiz":
            qs = [q.get("question") for q in (payload.get("questions") or []) if isinstance(q, dict) and q.get("question")]
            parts.append(f"quiz ({len(qs)} question(s))")
            if qs:
                parts.append(str(qs[0]).strip()[:120])
        elif btype == "flash_cards":
            cards = [c.get("front") for c in (payload.get("cards") or []) if isinstance(c, dict) and c.get("front")]
            parts.append(f"flash_cards ({len(cards)} card(s))")
            if cards:
                parts.append(str(cards[0]).strip()[:120])
        elif btype == "callout":
            body = str(payload.get("body") or "").strip().replace("\n", " ")
            parts.append(str(payload.get("label") or "callout"))
            if body:
                parts.append(body[:140])
        elif btype == "section":
            headings = [
                str(s.get("heading") or "").strip()
                for s in (payload.get("subsections") or [])
                if isinstance(s, dict) and s.get("heading")
            ]
            if headings:
                parts.append("; ".join(headings[:3])[:140])
            else:
                intro = str(payload.get("intro") or "").strip().replace("\n", " ")
                if intro:
                    parts.append(intro[:140])
        else:
            body = str(payload.get("body") or payload.get("text") or "").strip().replace("\n", " ")
            if body:
                parts.append(body[:140])
        detail = " — ".join(p for p in parts if p)
        return f"{btype} block ({detail})" if detail else f"{btype} block on {chapter_title}"

    async def attach_bridge_text(
        self,
        block: Block,
        *,
        chapter: Chapter,
        previous_block: Block | None,
        language: str,
    ) -> None:
        """If the block carries a ``transition_in`` hint, generate a short
        plain-text bridge paragraph and store it on the block's payload as
        ``bridge_text``. The hint stays on ``metadata`` so the bridge can be
        regenerated when the target block is replaced or refreshed.
        """
        hint = str((block.metadata or {}).get("transition_in") or "").strip()
        if not hint or previous_block is None:
            block.payload.pop("bridge_text", None)
            return

        previous_summary = self._summarize_block_for_bridge(previous_block, chapter.title)
        target_summary = self._summarize_block_for_bridge(block, chapter.title)
        try:
            text = await generate_bridge_text(
                chapter_title=chapter.title,
                previous_block_summary=previous_summary,
                next_block_hint=hint,
                language=language,
                target_block_summary=target_summary,
            )
        except Exception as exc:  # noqa: BLE001
            logger.warning(f"bridge_text generation failed: {exc}")
            text = ""

        if text:
            block.payload["bridge_text"] = text
        else:
            block.payload.pop("bridge_text", None)

    async def _attach_bridge_text(
        self,
        block: Block,
        *,
        chapter: Chapter,
        previous_block: Block | None,
        language: str,
    ) -> None:
        await self.attach_bridge_text(
            block,
            chapter=chapter,
            previous_block=previous_block,
            language=language,
        )

    # ── Planning ─────────────────────────────────────────────────────────

    async def _plan_if_needed(
        self,
        book_id: str,
        chapter: Chapter,
        page: Page,
        stream: BookStream,
        *,
        language: str = "en",
        depth: str | None = None,
        exploration: ExplorationReport | None = None,
    ) -> None:
        if page.blocks:
            return
        page.status = PageStatus.PLANNING
        self.storage.save_page(page)
        await stream.book_event(
            "page_planning",
            {"page_id": page.id, "chapter_id": chapter.id, "title": page.title},
            stage=STAGE_PAGE_PLAN,
        )

        book = self.storage.load_book(book_id)
        allowed = _parse_allowed_block_types(
            (book.metadata or {}).get("block_types") if book is not None else None
        )
        planned = await self.architect.plan_blocks_async(
            chapter,
            exploration=exploration,
            language=language,
            depth=depth,
            allowed=allowed,
        )
        page.blocks = planned
        if not page.content_type:
            page.content_type = chapter.content_type
        if not page.learning_objectives:
            page.learning_objectives = list(chapter.learning_objectives)
        page.updated_at = time.time()
        self.storage.save_page(page)

        await stream.book_event(
            "page_planned",
            {
                "page_id": page.id,
                "chapter_id": chapter.id,
                "block_types": [b.type.value for b in page.blocks],
            },
            stage=STAGE_PAGE_PLAN,
        )

    # ── Status aggregation ─────────────────────────────────────────────

    @staticmethod
    def _finalize_page_status(page: Page) -> None:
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


__all__ = ["BookCompiler", "CompilerOptions"]
