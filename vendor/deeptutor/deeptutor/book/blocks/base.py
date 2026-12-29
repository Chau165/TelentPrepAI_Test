"""
BlockGenerator base class
=========================

A BlockGenerator turns a ``Block`` (with ``params``) plus some shared context
(book / chapter / page / KB) into a populated ``Block`` (``payload`` filled,
``status`` set to READY/ERROR).

Generators are stateless and are looked up by ``BlockType`` via
``get_block_registry()``.
"""

from __future__ import annotations

from abc import ABC, abstractmethod
import asyncio
from dataclasses import dataclass, field
import logging
import re
from typing import Any

from ..models import (
    Block,
    BlockStatus,
    BlockType,
    Chapter,
    ExplorationReport,
    Page,
    SourceAnchor,
)

logger = logging.getLogger(__name__)


class GenerationFailure(Exception):
    """Raised by a generator to mark the block as ERROR."""


def _classify_failure(message: str) -> str:
    """Bucket a generator failure so the UI can say whether a retry is worth it.

    Substring matching on an error string is crude, and the ordering is what
    keeps it honest: a provider's own rejection must be recognised as one
    before the heuristics that look for the *model's* misbehaviour get a turn.
    """
    if message.startswith("invalid_quiz:"):
        return "invalid_quiz"
    lower = (message or "").lower()
    # First, because a provider's rejection quotes the field it objected to.
    # DeepSeek's "the reasoning_content in the thinking mode must be passed
    # back to the API" was landing in `prompt_leak` — permanently un-retryable,
    # and blaming the model for what was a bug in how we replayed its history.
    if "invalid_request_error" in lower or "must be passed back" in lower:
        return "provider_error"
    if "json" in lower or "object found" in lower or "parse" in lower:
        return "json_parse"
    if "empty" in lower or "did not return" in lower or "returned no" in lower:
        return "empty_response"
    if "timeout" in lower or "timed out" in lower or re.search(r"\bstalled\b", lower):
        return "timeout"
    if "rate limit" in lower or "429" in lower:
        return "rate_limit"
    # `"prompt" in lower` deliberately dropped: it also matches "prompt_tokens",
    # which appears in ordinary usage payloads.
    if "<think" in lower or "reasoning_content" in lower or "system prompt" in lower:
        return "prompt_leak"
    if "api" in lower or "llm" in lower or "provider" in lower:
        return "provider_error"
    return "generator_error"


def _failure_metadata(exc: Exception, source: str) -> dict[str, Any]:
    message = str(exc)
    kind = _classify_failure(message)
    return {
        "kind": kind,
        "message": message,
        "retryable": kind
        in {
            "invalid_quiz",
            "json_parse",
            "empty_response",
            "timeout",
            "rate_limit",
            "provider_error",
            "generator_error",
        },
        "source": source,
    }


@dataclass
class BlockContext:
    """Everything a generator might need outside the block itself."""

    book_id: str
    chapter: Chapter
    page: Page
    block: Block
    language: str = "en"
    knowledge_bases: list[str] = field(default_factory=list)
    rag_enabled: bool = True
    extra: dict[str, Any] = field(default_factory=dict)
    # BookEngine v2 — fed in by ``BookCompiler`` so generators can reuse the
    # exploration sweep instead of re-issuing RAG calls.
    exploration: ExplorationReport | None = None
    # Transient academic recovery inputs (never persisted in block.params or
    # request fingerprints) so generators can edit the original block locally.
    recovery_original_payload: dict[str, Any] | None = None
    recovery_hint: str = ""

    @property
    def primary_kb(self) -> str | None:
        return self.knowledge_bases[0] if self.knowledge_bases else None

    def relevant_chunks(self, query: str, *, limit: int = 6) -> list:
        """Return ``SourceChunk`` objects from ``self.exploration`` that look
        relevant to *query* (cheap keyword overlap heuristic). Empty list when
        no exploration is attached."""
        if self.exploration is None or not self.exploration.chunks:
            return []
        tokens = {t for t in (query or "").lower().split() if len(t) > 2}
        if not tokens:
            return self.exploration.chunks[:limit]

        scored: list[tuple[float, Any]] = []
        for ch in self.exploration.chunks:
            text = (ch.text or "").lower()
            q = (ch.query or "").lower()
            hits = sum(1 for tok in tokens if tok in text or tok in q)
            if hits == 0:
                continue
            scored.append((hits + 0.01 * (ch.score or 0.0), ch))
        scored.sort(key=lambda pair: -pair[0])
        return [ch for _, ch in scored[:limit]]


class BlockGenerator(ABC):
    """Base class for all block generators."""

    block_type: BlockType  # subclasses MUST override

    async def generate(self, ctx: BlockContext) -> Block:
        """Public entry point. Wraps ``_generate`` with status book-keeping."""
        block = ctx.block
        block.status = BlockStatus.GENERATING
        block.error = ""
        try:
            payload, anchors, metadata = await self._generate(ctx)
        except GenerationFailure as exc:
            block.status = BlockStatus.ERROR
            block.error = str(exc)
            block.metadata = {
                **block.metadata,
                "failure": _failure_metadata(exc, self.__class__.__name__),
            }
            return block
        except asyncio.CancelledError:
            raise
        except Exception as exc:
            logger.warning(f"Generator {self.__class__.__name__} raised: {exc}", exc_info=True)
            block.status = BlockStatus.ERROR
            block.error = str(exc)
            block.metadata = {
                **block.metadata,
                "failure": _failure_metadata(exc, self.__class__.__name__),
            }
            return block

        block.payload = payload or {}
        # Không để citation-id/đường dẫn cục bộ lọt vào văn bản học viên.
        # Payload mã (figure/interactive/code/animation) giữ nguyên vì làm
        # sạch chuỗi có thể phá vỡ cú pháp.
        if block.type not in {BlockType.FIGURE, BlockType.INTERACTIVE, BlockType.ANIMATION, BlockType.CODE}:
            from ..integrity import sanitize_learner_text

            def _clean(value: Any) -> Any:
                if isinstance(value, str):
                    return sanitize_learner_text(value)
                if isinstance(value, list):
                    return [_clean(v) for v in value]
                if isinstance(value, dict):
                    return {k: _clean(v) for k, v in value.items()}
                return value

            block.payload = _clean(block.payload)
        if anchors:
            block.source_anchors = anchors
            # Neo cũ từ RAG thô (không SHA/trang/chunk): bổ sung neo chuẩn từ
            # manifest cho các mục mà payload thực sự chứa trọn token bắt buộc.
            if not any(a.document_sha256 for a in anchors):
                try:
                    extra = self._evidence_anchors(ctx, block)
                    if extra:
                        merged = list(extra)
                        seen = {(a.chunk_id, a.item_id) for a in merged}
                        for a in anchors:
                            key = (a.chunk_id, a.item_id)
                            if key not in seen:
                                merged.append(a)
                                seen.add(key)
                        block.source_anchors = merged[:8]
                except Exception:  # noqa: BLE001
                    pass
        else:
            # Chỉ gắn neo khi payload thực sự chứa toàn bộ token bắt buộc của
            # mục nguồn — tránh nhân bản neo vô căn cứ để đạt quota.
            try:
                block.source_anchors = self._evidence_anchors(ctx, block) or block.source_anchors
            except Exception:  # noqa: BLE001
                pass
        if ctx.exploration:
            from ..source_manifest import resolve_anchor_identity
            manifests = list(getattr(ctx.exploration, "source_manifests", []) or [])
            block.source_anchors = [SourceAnchor(**resolve_anchor_identity(a.model_dump(), manifests))
                                    for a in block.source_anchors]
        # Keep retrieval candidates traceable without claiming independent support.
        block.source_anchors = [a.model_copy(update={"evidence_role": "CANDIDATE_V1"})
                                for a in block.source_anchors]
        if metadata:
            block.metadata = {**block.metadata, **metadata}
        block.metadata.pop("failure", None)
        block.status = BlockStatus.READY
        return block

    @staticmethod
    def _evidence_anchors(ctx: BlockContext, block: Block) -> list[SourceAnchor]:
        """Neo manifest cho các mục mà payload chứa trọn token bắt buộc."""
        manifests = list(getattr(ctx.exploration, "source_manifests", []) or []) if ctx.exploration else []
        if not manifests:
            return []
        from ..source_manifest import anchor_for_item, norm_match

        import json as _json

        payload_norm = norm_match(_json.dumps(block.payload or {}, ensure_ascii=False, default=str))
        wanted = set(block.params.get("source_item_ids") or [])
        anchors: list[SourceAnchor] = []
        for manifest in manifests:
            for item in manifest.get("items", []):
                if not item.get("required"):
                    continue
                if wanted and item.get("id") not in wanted:
                    continue
                quote_norm = norm_match(str(item.get("quote") or "")[:160])
                need = [
                    t for t in (item.get("required_tokens") or [])
                    if len(t) >= 2 and len(t) <= 44 and t.count("=") <= 1 and ":" not in t
                ]
                need = list(dict.fromkeys(need))
                if (len(quote_norm) >= 24 and quote_norm in payload_norm) or (
                        need and all(norm_match(t) in payload_norm for t in need)):
                    anchors.append(SourceAnchor(**anchor_for_item(item, kb_name=str(manifest.get("kb_name") or ""))))
                    if len(anchors) >= 4:
                        return anchors
        return anchors

    @abstractmethod
    async def _generate(
        self, ctx: BlockContext
    ) -> tuple[dict[str, Any], list[SourceAnchor], dict[str, Any]]:
        """Subclasses return (payload, source_anchors, metadata)."""


class BlockGeneratorRegistry:
    """In-memory registry mapping ``BlockType`` → generator instance."""

    def __init__(self) -> None:
        self._registry: dict[BlockType, BlockGenerator] = {}

    def register(self, generator: BlockGenerator) -> None:
        self._registry[generator.block_type] = generator

    def get(self, block_type: BlockType) -> BlockGenerator | None:
        return self._registry.get(block_type)

    def types(self) -> list[BlockType]:
        return list(self._registry.keys())


_REGISTRY: BlockGeneratorRegistry | None = None


def get_block_registry() -> BlockGeneratorRegistry:
    global _REGISTRY
    if _REGISTRY is None:
        _REGISTRY = _build_default_registry()
    return _REGISTRY


def _build_default_registry() -> BlockGeneratorRegistry:
    registry = BlockGeneratorRegistry()
    # Lazy imports to avoid circular deps
    from .animation import AnimationGenerator
    from .callout import CalloutGenerator
    from .code import CodeGenerator
    from .concept_graph import ConceptGraphGenerator
    from .deep_dive import DeepDiveGenerator
    from .figure import FigureGenerator
    from .flash_cards import FlashCardsGenerator
    from .interactive import InteractiveGenerator
    from .quiz import QuizGenerator
    from .section import SectionGenerator
    from .text import TextGenerator
    from .timeline import TimelineGenerator
    from .user_note import UserNoteGenerator

    for cls in (
        TextGenerator,
        CalloutGenerator,
        QuizGenerator,
        UserNoteGenerator,
        FigureGenerator,
        InteractiveGenerator,
        AnimationGenerator,
        CodeGenerator,
        TimelineGenerator,
        FlashCardsGenerator,
        DeepDiveGenerator,
        ConceptGraphGenerator,
        SectionGenerator,
    ):
        registry.register(cls())
    return registry


__all__ = [
    "BlockContext",
    "BlockGenerator",
    "BlockGeneratorRegistry",
    "GenerationFailure",
    "get_block_registry",
]
