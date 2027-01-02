"""Flash-cards block – LLM-generated study cards.

Returns ``cards: [{front, back, hint}]`` ready for the frontend
``FlashCardsBlock`` component.

Prompts live in ``deeptutor/book/prompts/{en,zh}/flash_cards.yaml``.
"""

from __future__ import annotations

import copy
import json
from typing import Any

from ..models import BlockType, SourceAnchor
from ._llm_writer import llm_json
from ._prompts import get_book_prompt, load_book_prompts
from .base import BlockContext, BlockGenerator, GenerationFailure


class FlashCardsGenerator(BlockGenerator):
    block_type = BlockType.FLASH_CARDS

    async def _generate(
        self, ctx: BlockContext
    ) -> tuple[dict[str, Any], list[SourceAnchor], dict[str, Any]]:
        params = ctx.block.params
        chapter_title = params.get("chapter_title", ctx.chapter.title)
        chapter_summary = params.get("chapter_summary", ctx.chapter.summary)
        objectives = params.get("objectives") or ctx.chapter.learning_objectives
        count = max(3, min(8, int(params.get("count") or 5)))

        prompts = load_book_prompts("flash_cards", ctx.language)
        none_label = "(无)" if ctx.language == "zh" else "(none)"
        system_prompt = get_book_prompt(prompts, "system_template").format(count=count)
        user_prompt = get_book_prompt(prompts, "user_template").format(
            chapter_title=chapter_title,
            chapter_summary=chapter_summary or none_label,
            objectives_inline="; ".join(objectives) or none_label,
        )
        recovery_hint = str(ctx.recovery_hint or params.get("_recovery_hint") or "").strip()
        original_payload = ctx.recovery_original_payload
        if (
            recovery_hint
            and isinstance(original_payload, dict)
            and isinstance(original_payload.get("cards"), list)
            and original_payload.get("cards")
        ):
            return await self._repair_preserving(ctx, original_payload, recovery_hint)
        if recovery_hint:
            user_prompt = f"{user_prompt}\n\n[Recovery constraint] {recovery_hint}"
        data = await llm_json(
            user_prompt=user_prompt,
            system_prompt=system_prompt,
            max_tokens=900,
            temperature=0.4,
            language=ctx.language,
            expected_key="cards",
            reasoning_effort="none",
        )
        cards_raw = data.get("cards") if isinstance(data, dict) else None
        cards: list[dict[str, str]] = []
        if isinstance(cards_raw, list):
            for item in cards_raw[:count]:
                if not isinstance(item, dict):
                    continue
                front = str(item.get("front") or "").strip()
                back = str(item.get("back") or "").strip()
                if not front or not back:
                    continue
                cards.append(
                    {
                        "front": front[:300],
                        "back": back[:600],
                        "hint": str(item.get("hint") or "").strip()[:200],
                    }
                )
        if not cards:
            raise GenerationFailure("LLM did not return any flashcards.")
        return (
            {"cards": cards},
            [],
            data.get("_metadata") if isinstance(data.get("_metadata"), dict) else {},
        )

    async def _repair_preserving(
        self,
        ctx: BlockContext,
        original_payload: dict[str, Any],
        recovery_hint: str,
    ) -> tuple[dict[str, Any], list[SourceAnchor], dict[str, Any]]:
        """Perform a single localized, content-preserving repair on existing flashcards."""
        orig_cards = [c for c in (original_payload.get("cards") or []) if isinstance(c, dict)]
        allow_bridge_edit = bool(ctx.block.params.get("_allow_bridge_edit"))
        adjacent_outline = ctx.block.params.get("_adjacent_outline") if allow_bridge_edit else None
        orig_json_obj: dict[str, Any] = {"cards": orig_cards}
        bridge_schema = ""
        bridge_rule = ""
        if allow_bridge_edit:
            orig_json_obj["bridge_text"] = str(original_payload.get("bridge_text") or "")
            bridge_schema = ', "bridge_text": string'
            bridge_rule = (
                "\n5. Because bridge_text is explicitly targeted, you may revise ONLY bridge_text "
                "so it accurately describes the transition grounded in the actual block content and adjacent blocks "
                f"(adjacent outline: {json.dumps(adjacent_outline or {}, ensure_ascii=False)}). "
                "Keep cards VERBATIM and do NOT introduce unsupported factual claims."
            )
        orig_json = json.dumps(orig_json_obj, ensure_ascii=False)
        system_prompt = (
            "You are performing a surgical academic repair on existing flashcards. "
            f"Output STRICT JSON: {{\"cards\": [{{\"front\": string, \"back\": string, \"hint\": string}}]{bridge_schema}}}. "
            "RULES:\n"
            "1. Make the SMALLEST localized addition or correction needed to satisfy the recovery constraint.\n"
            "2. Preserve EVERY existing valid card, formula, number, example, hint, and order VERBATIM. "
            "Do NOT paraphrase, rewrite, shorten, or delete existing valid cards.\n"
            "3. Only replace text if the recovery constraint explicitly identifies a mathematical error or typo.\n"
            "4. If the existing cards already satisfy the recovery constraint, return them unchanged."
            f"{bridge_rule}"
        )
        user_prompt = (
            f"[Recovery constraint]\n{recovery_hint}\n\n"
            f"[Authoritative original flashcards JSON]\n{orig_json}\n\n"
            "Return the minimally updated JSON only."
        )
        data = await llm_json(
            user_prompt=user_prompt,
            system_prompt=system_prompt,
            max_tokens=min(4000, max(1200, int(len(orig_json) * 1.6))),
            temperature=0.0,
            language=ctx.language,
            expected_key="cards",
            reasoning_effort="none",
        )
        cards_raw = data.get("cards") if isinstance(data, dict) else None
        if not isinstance(cards_raw, list) or not cards_raw:
            raise GenerationFailure("LLM returned invalid localized flashcard repair.")
        merged_cards: list[dict[str, Any]] = []
        for idx, item in enumerate(cards_raw):
            if not isinstance(item, dict):
                continue
            front = str(item.get("front") or "").strip()
            back = str(item.get("back") or "").strip()
            if not front or not back:
                continue
            entry = copy.deepcopy(orig_cards[idx]) if idx < len(orig_cards) else {}
            entry["front"] = front
            entry["back"] = back
            if isinstance(item.get("hint"), str) and item["hint"].strip():
                entry["hint"] = item["hint"].strip()
            merged_cards.append(entry)
        if not merged_cards:
            raise GenerationFailure("LLM returned no flashcards during localized repair.")
        merged = copy.deepcopy(original_payload)
        merged["cards"] = merged_cards
        if allow_bridge_edit:
            new_bridge = str(data.get("bridge_text") or "").strip() if isinstance(data, dict) else ""
            if new_bridge:
                merged["bridge_text"] = new_bridge
        return merged, list(ctx.block.source_anchors or []), {"recovery_mode": "localized_preserving"}


__all__ = ["FlashCardsGenerator"]
