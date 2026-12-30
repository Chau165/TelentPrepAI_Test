"""Callout block – key idea / common pitfall / summary highlight.

Prompts live in ``deeptutor/book/prompts/{en,zh}/callout.yaml``.
"""

from __future__ import annotations

from typing import Any

from ..models import BlockType, SourceAnchor
from ._llm_writer import llm_text
from ._prompts import get_book_prompt, load_book_prompts
from .base import BlockContext, BlockGenerator, GenerationFailure

_VARIANT_LABELS = {
    "key_idea": ("Key Idea", "核心要点"),
    "common_pitfall": ("Watch Out", "常见误区"),
    "summary": ("Summary", "小结"),
    "tip": ("Tip", "小提示"),
}


class CalloutGenerator(BlockGenerator):
    block_type = BlockType.CALLOUT

    async def _generate(
        self, ctx: BlockContext
    ) -> tuple[dict[str, Any], list[SourceAnchor], dict[str, Any]]:
        params = ctx.block.params
        variant = str(params.get("variant") or "key_idea")
        labels = _VARIANT_LABELS.get(variant, _VARIANT_LABELS["key_idea"])
        label = labels[1] if ctx.language == "zh" else labels[0]

        chapter_title = params.get("chapter_title", ctx.chapter.title)
        chapter_summary = params.get("chapter_summary", ctx.chapter.summary)
        objectives = params.get("objectives") or ctx.chapter.learning_objectives

        recovery_hint = str(ctx.recovery_hint or params.get("_recovery_hint") or "").strip()
        original_payload = ctx.recovery_original_payload
        if (
            recovery_hint
            and isinstance(original_payload, dict)
            and str(original_payload.get("body") or "").strip()
        ):
            return await self._repair_preserving(ctx, original_payload, recovery_hint)

        prompts = load_book_prompts("callout", ctx.language)
        none_label = "(无)" if ctx.language == "zh" else "(none)"
        user_prompt = get_book_prompt(prompts, "user_template").format(
            chapter_title=chapter_title,
            chapter_summary=chapter_summary or none_label,
            objectives_inline="; ".join(objectives) or none_label,
            variant=variant,
            label=label,
        )
        body = await llm_text(
            user_prompt=user_prompt,
            system_prompt=get_book_prompt(prompts, "system"),
            max_tokens=250,
            temperature=0.5,
            language=ctx.language,
            reasoning_effort="none",
        )
        if not body.strip():
            raise GenerationFailure("LLM returned no visible callout content.")
        return (
            {"variant": variant, "label": label, "body": body},
            [],
            {},
        )

    async def _repair_preserving(
        self,
        ctx: BlockContext,
        original_payload: dict[str, Any],
        recovery_hint: str,
    ) -> tuple[dict[str, Any], list[SourceAnchor], dict[str, Any]]:
        """Perform a single localized, content-preserving repair on a callout block."""
        import copy
        import json

        from ._llm_writer import llm_json

        orig_body = str(original_payload.get("body") or "")
        orig_bridge = str(original_payload.get("bridge_text") or "")
        orig_json = json.dumps({"body": orig_body, "bridge_text": orig_bridge}, ensure_ascii=False)
        system_prompt = (
            "You are performing a surgical academic repair on an existing textbook callout block. "
            "Output STRICT JSON: {\"body\": string, \"bridge_text\": string}. "
            "RULES:\n"
            "1. Make the SMALLEST localized correction needed to satisfy the recovery constraint.\n"
            "2. If the recovery constraint targets bridge_text only, keep body VERBATIM character-for-character.\n"
            "3. Preserve every valid formula, condition, and sentence VERBATIM. Do NOT rewrite valid content.\n"
            "4. Never claim an internal diagram proves mathematical correctness or is an original PDF figure.\n"
            "5. If the callout already satisfies the recovery constraint, return it unchanged."
        )
        user_prompt = (
            f"[Recovery constraint]\n{recovery_hint}\n\n"
            f"[Authoritative original callout JSON]\n{orig_json}\n\n"
            "Return the minimally updated JSON only."
        )
        data = await llm_json(
            user_prompt=user_prompt,
            system_prompt=system_prompt,
            max_tokens=min(2400, max(900, int(len(orig_json) * 1.6))),
            temperature=0.0,
            language=ctx.language,
            expected_key="body",
            reasoning_effort="none",
        )
        if not isinstance(data, dict) or not str(data.get("body") or "").strip():
            raise GenerationFailure("LLM returned invalid localized callout repair.")
        merged = copy.deepcopy(original_payload)
        merged["body"] = str(data["body"]).strip()
        if isinstance(data.get("bridge_text"), str) and data["bridge_text"].strip():
            merged["bridge_text"] = data["bridge_text"].strip()
        elif orig_bridge:
            merged["bridge_text"] = orig_bridge
        return merged, list(ctx.block.source_anchors or []), {"recovery_mode": "localized_preserving"}


__all__ = ["CalloutGenerator"]
