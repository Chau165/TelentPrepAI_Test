"""Text block generator – Markdown body.

Also exposes :func:`generate_bridge_text` so the compiler can attach a short
1-2 sentence transition to *any* block's payload (not as a separate block).

Prompts live in ``deeptutor/book/prompts/{en,zh}/text.yaml``.
"""

from __future__ import annotations

from typing import Any

from ..models import BlockType, SourceAnchor
from ._llm_writer import llm_text
from ._prompts import get_book_prompt, load_book_prompts
from ._rag_helpers import optional_rag_lookup
from .base import BlockContext, BlockGenerator, GenerationFailure

_NONE_LABEL = {"zh": "(无)", "en": "(none)"}


def _format_objectives(objectives: list[str]) -> str:
    return "\n".join(f"- {o}" for o in objectives) or "(none)"


def _none_label(language: str) -> str:
    return _NONE_LABEL.get(language, _NONE_LABEL["en"])


class TextGenerator(BlockGenerator):
    block_type = BlockType.TEXT

    async def _generate(
        self, ctx: BlockContext
    ) -> tuple[dict[str, Any], list[SourceAnchor], dict[str, Any]]:
        params = ctx.block.params
        chapter_title = params.get("chapter_title", ctx.chapter.title)
        chapter_summary = params.get("chapter_summary", ctx.chapter.summary)
        objectives: list[str] = params.get("objectives") or ctx.chapter.learning_objectives
        role: str = str(params.get("role") or "explanation")
        previous_block_summary: str = str(params.get("previous_block_summary") or "")

        recovery_hint = str(ctx.recovery_hint or params.get("_recovery_hint") or "").strip()
        original_payload = ctx.recovery_original_payload
        if (
            recovery_hint
            and isinstance(original_payload, dict)
            and str(original_payload.get("body") or "").strip()
        ):
            return await self._repair_preserving(ctx, original_payload, recovery_hint)

        rag = await optional_rag_lookup(
            query=f"{chapter_title}: {role}. Objectives: {'; '.join(objectives)}",
            ctx=ctx,
        )

        prompts = load_book_prompts("text", ctx.language)
        none_label = _none_label(ctx.language)
        rag_section = f"\n[Relevant source material]\n{rag.text}\n" if rag.text else ""
        prev_section = (
            f"\n[Previous block recap]\n{previous_block_summary}\n"
            if previous_block_summary
            else ""
        )
        user_prompt = get_book_prompt(prompts, "user_template").format(
            chapter_title=chapter_title,
            chapter_summary=chapter_summary or none_label,
            objectives_block=_format_objectives(objectives),
            role=role,
            previous_section=prev_section,
            rag_section=rag_section,
        )
        body = await llm_text(
            user_prompt=user_prompt,
            system_prompt=get_book_prompt(prompts, "system"),
            max_tokens=1400,
            temperature=0.45,
            language=ctx.language,
            reasoning_effort="none",
        )
        if not body.strip():
            raise GenerationFailure("LLM returned no visible text content.")

        return (
            {
                "format": "markdown",
                "body": body,
                "role": role,
            },
            rag.anchors,
            {"used_rag": rag.used, "kb": ctx.primary_kb},
        )

    async def _repair_preserving(
        self,
        ctx: BlockContext,
        original_payload: dict[str, Any],
        recovery_hint: str,
    ) -> tuple[dict[str, Any], list[SourceAnchor], dict[str, Any]]:
        """Perform a single localized, content-preserving repair on a text block."""
        import copy
        import json

        from ._llm_writer import llm_json

        orig_body = str(original_payload.get("body") or "")
        orig_bridge = str(original_payload.get("bridge_text") or "")
        orig_json = json.dumps({"body": orig_body, "bridge_text": orig_bridge}, ensure_ascii=False)
        system_prompt = (
            "You are performing a surgical academic repair on an existing textbook text block. "
            "Output STRICT JSON: {\"body\": string, \"bridge_text\": string}. "
            "RULES:\n"
            "1. Make the SMALLEST localized correction needed to satisfy the recovery constraint.\n"
            "2. If the recovery constraint targets bridge_text only, keep body VERBATIM character-for-character.\n"
            "3. Preserve every valid formula, table, number, condition, and sentence VERBATIM. "
            "Do NOT paraphrase, shorten, or delete valid teaching content.\n"
            "4. Never claim an internal diagram proves mathematical correctness or is an original PDF figure.\n"
            "5. If the block already satisfies the recovery constraint, return it unchanged."
        )
        user_prompt = (
            f"[Recovery constraint]\n{recovery_hint}\n\n"
            f"[Authoritative original text block JSON]\n{orig_json}\n\n"
            "Return the minimally updated JSON only."
        )
        data = await llm_json(
            user_prompt=user_prompt,
            system_prompt=system_prompt,
            max_tokens=min(4000, max(1200, int(len(orig_json) * 1.5))),
            temperature=0.0,
            language=ctx.language,
            expected_key="body",
            reasoning_effort="none",
        )
        if not isinstance(data, dict) or not str(data.get("body") or "").strip():
            raise GenerationFailure("LLM returned invalid localized text repair.")
        merged = copy.deepcopy(original_payload)
        merged["body"] = str(data["body"]).strip()
        if isinstance(data.get("bridge_text"), str) and data["bridge_text"].strip():
            merged["bridge_text"] = data["bridge_text"].strip()
        elif orig_bridge:
            merged["bridge_text"] = orig_bridge
        return merged, list(ctx.block.source_anchors or []), {"recovery_mode": "localized_preserving"}


async def generate_bridge_text(
    *,
    chapter_title: str,
    previous_block_summary: str,
    next_block_hint: str,
    language: str,
    target_block_summary: str = "",
) -> str:
    """Produce 1-2 short Markdown sentences that bridge two adjacent blocks.

    Used by :class:`deeptutor.book.compiler.BookCompiler` to attach a plain
    transition paragraph onto a target block's ``payload['bridge_text']``,
    instead of materialising a dedicated bridge block.
    """
    prompts = load_book_prompts("text", language)
    none_label = _none_label(language)
    template = get_book_prompt(prompts, "bridge_user_template")
    fmt_kwargs = dict(
        chapter_title=chapter_title,
        previous_block_summary=previous_block_summary or none_label,
        next_block_hint=next_block_hint or none_label,
    )
    if "{target_block_summary}" in template:
        fmt_kwargs["target_block_summary"] = target_block_summary or none_label
    user_prompt = template.format(**fmt_kwargs)
    body = await llm_text(
        user_prompt=user_prompt,
        system_prompt=get_book_prompt(prompts, "bridge_system"),
        max_tokens=300,
        temperature=0.5,
        language=language,
        reasoning_effort="none",
    )
    return body.strip()


__all__ = ["TextGenerator", "generate_bridge_text"]
