"""
Section block generator
=======================

Long-form section block (1500-2500 words) introduced in BookEngine v2.

Generation is a *two-pass* pipeline:

1. **Outline pass** — single LLM call returns a JSON ``{intro, subsections,
   key_takeaway}`` plan. ``subsections`` is a list of
   ``{heading, role, focus, target_words}`` items. The pass is grounded by
   ``ExplorationReport`` chunks (no extra RAG round-trip when chunks are
   already cached).
2. **Fill pass** — every subsection is materialised in parallel with
   ``asyncio.gather`` using ``llm_text``. Each subsection LLM call sees only
   its own slot prompt + the relevant local chunks.

The final payload combines intro + filled subsections + key takeaway, ready
for ``SectionBlock.tsx`` on the frontend (see Phase 4.d).
"""

from __future__ import annotations

import asyncio
import copy
import json
import logging
from typing import Any

from ..models import BlockType, SourceAnchor, SourceChunk
from ._llm_writer import llm_json, llm_text
from ._prompts import get_book_prompt, load_book_prompts
from ._rag_helpers import optional_rag_lookup
from .base import BlockContext, BlockGenerator, GenerationFailure

logger = logging.getLogger(__name__)


def _subsection_token_budget(target_words: int) -> int:
    """Token ceiling that actually fits *target_words*.

    A flat cap silently truncated the deeper settings: asking for 1.6x the prose
    and leaving the ceiling at 1200 tokens produced a section that stops
    mid-sentence. Budget generously — the model stops when it is done, so a
    high ceiling costs nothing on shorter sections, while too low a one is
    unrecoverable. CJK needs more tokens per word than English, hence the
    deliberately loose ratio.
    """
    words = max(1, int(target_words or 0))
    return max(1200, min(8000, int(words * 3.0) + 400))


_DEFAULT_SUBSECTION_WORDS = 320


def _clip(text: str, limit: int) -> str:
    text = (text or "").strip()
    if len(text) <= limit:
        return text
    return text[:limit].rstrip() + "…"


def _none_label(language: str) -> str:
    return "(无)" if language == "zh" else "(none)"


def build_obligation_context(
    source_item_ids: list[str] | None,
    manifests: list[dict[str, Any]] | None,
    *,
    max_chars: int = 3600,
) -> tuple[str, dict[str, Any]]:
    """Format assigned source items (with full quotes & paired answers) within a hard char budget.

    Never silently drops an item: any overflow is reported via ``truncated`` and ``omitted_ids``.
    """
    wanted = [str(x) for x in (source_item_ids or []) if x]
    if not wanted or not manifests:
        return "", {"included_ids": [], "omitted_ids": [], "truncated": False, "budget_chars": max_chars}

    items_by_id: dict[str, tuple[dict[str, Any], dict[str, Any]]] = {}
    for manifest in manifests:
        for item in manifest.get("items") or []:
            iid = str(item.get("id") or "")
            if iid:
                items_by_id[iid] = (item, manifest)

    lines: list[str] = []
    included: list[str] = []
    omitted: list[str] = []
    used = 0
    for sid in wanted:
        entry = items_by_id.get(sid)
        if not entry:
            continue
        item, manifest = entry
        label = str(item.get("label") or "")
        kind = str(item.get("kind") or "")
        quote = str(item.get("quote") or "").strip()
        ans_line = ""
        if kind == "EXERCISE" and label:
            for cand in manifest.get("items") or []:
                if cand.get("kind") == "ANSWER" and str(cand.get("label") or "") == label:
                    ans_line = f"\n  Đáp án gốc: {str(cand.get('quote') or '').strip()}"
                    break
        req_toks = ", ".join(str(t) for t in (item.get("required_tokens") or [])[:12])
        tok_line = f"\n  Biểu thức/dữ kiện bắt buộc: {req_toks}" if req_toks else ""
        block = f"- [{kind} {label} | id={sid}] {quote}{ans_line}{tok_line}"
        cost = len(block) + (1 if lines else 0)
        if used + cost > max_chars:
            omitted.append(sid)
            continue
        lines.append(block)
        included.append(sid)
        used += cost

    meta = {
        "included_ids": included,
        "omitted_ids": omitted,
        "truncated": bool(omitted),
        "budget_chars": max_chars,
        "used_chars": used,
    }
    return "\n".join(lines), meta


# ─────────────────────────────────────────────────────────────────────────────
# Generator
# ─────────────────────────────────────────────────────────────────────────────


class SectionGenerator(BlockGenerator):
    block_type = BlockType.SECTION

    async def _generate(
        self, ctx: BlockContext
    ) -> tuple[dict[str, Any], list[SourceAnchor], dict[str, Any]]:
        params = ctx.block.params
        chapter_title = params.get("chapter_title", ctx.chapter.title)
        chapter_summary = params.get("chapter_summary", ctx.chapter.summary)
        objectives: list[str] = params.get("objectives") or ctx.chapter.learning_objectives or []
        focus_topic: str = str(params.get("focus") or chapter_title)
        section_role: str = str(params.get("role") or "core")
        target_words: int = int(params.get("target_words") or 1800)

        # Pull local evidence first; fall back to a single live RAG call only
        # when the cached sweep returned nothing.
        rag = await optional_rag_lookup(
            query=f"{chapter_title}: {focus_topic}",
            ctx=ctx,
        )

        # Inject assigned source obligations explicitly (full givens, subparts, answers)
        # so worked examples like M(2;2)/N(2;3) or series/parallel steps are never dropped.
        manifests = list(getattr(ctx.exploration, "source_manifests", []) or []) if ctx.exploration else []
        ob_text, ob_meta = build_obligation_context(
            list(params.get("source_item_ids") or []),
            manifests,
            max_chars=3600,
        )
        combined_rag_context = (
            f"[MANDATORY ASSIGNED SOURCE ITEMS — preserve EVERY number, equation, subpart, and answer]\n{ob_text}\n\n{rag.text}"
            if ob_text
            else rag.text
        )

        recovery_hint = str(ctx.recovery_hint or params.get("_recovery_hint") or "").strip()
        original_payload = ctx.recovery_original_payload
        if (
            recovery_hint
            and isinstance(original_payload, dict)
            and isinstance(original_payload.get("subsections"), list)
            and original_payload.get("subsections")
        ):
            return await self._repair_preserving(
                ctx=ctx,
                original_payload=original_payload,
                recovery_hint=recovery_hint,
                rag_context=combined_rag_context,
                rag_anchors=list(rag.anchors),
                used_rag=rag.used,
                ob_meta=ob_meta,
            )

        # ── Pass 1: outline ───────────────────────────────────────────
        outline = await self._make_outline(
            ctx=ctx,
            chapter_title=chapter_title,
            chapter_summary=chapter_summary,
            objectives=objectives,
            focus_topic=focus_topic,
            section_role=section_role,
            target_words=target_words,
            rag_context=combined_rag_context,
        )
        if not outline.get("subsections"):
            raise GenerationFailure("SectionArchitect produced no subsections in outline pass.")

        # ── Pass 2: fill subsections in parallel ─────────────────────
        relevant_chunks: list[SourceChunk] = []
        try:
            relevant_chunks = ctx.relevant_chunks(focus_topic, limit=8)
        except Exception:  # noqa: BLE001
            relevant_chunks = []

        subs = outline["subsections"]
        assigned = [sub.get("source_item_ids") for sub in subs]
        requested_ids = [str(sid) for sid in (params.get("source_item_ids") or []) if sid]
        assigned_is_valid = all(
            isinstance(ids, list) and all(isinstance(sid, str) for sid in ids) for ids in assigned
        )
        child_results = (
            [build_obligation_context(ids, manifests, max_chars=3600) for ids in assigned]
            if assigned_is_valid else []
        )
        child_included = [sid for _, meta in child_results for sid in meta["included_ids"]]
        scoped = bool(requested_ids) and assigned_is_valid and all(
            not meta["truncated"] for _, meta in child_results
        ) and len(child_included) == len(set(child_included)) and set(child_included) == set(requested_ids)
        contexts = (
            [text for text, _ in child_results]
            if scoped else [ob_text for _ in subs]
        )
        coros = [
            self._fill_subsection(
                ctx=ctx,
                chapter_title=chapter_title,
                section_focus=focus_topic,
                outline_intro=outline.get("intro", ""),
                sub=sub,
                chunks=relevant_chunks,
                obligation_context=obligation_context,
            )
            for sub, obligation_context in zip(subs, contexts)
        ]
        bodies = await asyncio.gather(*coros, return_exceptions=False)

        filled: list[dict[str, Any]] = []
        for sub, body in zip(subs, bodies):
            filled.append(
                {
                    "heading": sub.get("heading") or "",
                    "role": sub.get("role") or "core",
                    "focus": sub.get("focus") or "",
                    "body": body or "",
                    "target_words": sub.get("target_words") or _DEFAULT_SUBSECTION_WORDS,
                }
            )

        payload = {
            "format": "section",
            "intro": outline.get("intro") or "",
            "subsections": filled,
            "key_takeaway": outline.get("key_takeaway") or "",
            "focus": focus_topic,
            "role": section_role,
        }

        anchors = list(rag.anchors)
        # Add anchors for any per-subsection chunks not yet covered.
        from ..source_manifest import anchor_from_chunk

        seen_keys = {(a.kind, a.ref, a.chunk_id, a.item_id) for a in anchors}
        for ch in relevant_chunks:
            canonical = anchor_from_chunk(ch)
            if canonical:
                anchor_obj = SourceAnchor(**canonical)
                anchor_obj.kb_name = anchor_obj.kb_name or str(ctx.primary_kb or "")[:120]
            else:
                anchor_obj = SourceAnchor(
                    kind=ch.source or "kb",
                    kb_name=str(ch.kb_name or ctx.primary_kb or "")[:120],
                    ref=str(ch.ref or ch.chunk_id or "").replace("\\", "/").split("/")[-1][:200],
                    snippet=_clip(ch.text or "", 300),
                )
            key = (anchor_obj.kind, anchor_obj.ref, anchor_obj.chunk_id, anchor_obj.item_id)
            if key in seen_keys:
                continue
            seen_keys.add(key)
            anchors.append(anchor_obj)

        metadata = {
            "subsection_count": len(filled),
            "outline_target_words": target_words,
            "used_rag": rag.used,
            "kb": ctx.primary_kb,
            "obligation_context": ob_meta,
            "obligation_scope": "assigned" if scoped else "unscoped",
            "subsection_source_item_ids": assigned if scoped else [],
        }
        return payload, anchors[:8], metadata

    # ------------------------------------------------------------------ #
    # Pass 1
    # ------------------------------------------------------------------ #

    async def _make_outline(
        self,
        *,
        ctx: BlockContext,
        chapter_title: str,
        chapter_summary: str,
        objectives: list[str],
        focus_topic: str,
        section_role: str,
        target_words: int,
        rag_context: str,
    ) -> dict[str, Any]:
        prompts = load_book_prompts("section", ctx.language)
        none_label = _none_label(ctx.language)
        obj_block = "\n".join(f"- {o}" for o in objectives) or none_label
        rag_section = (
            f"\n[Relevant source evidence]\n{_clip(rag_context, 5000)}\n" if rag_context else ""
        )
        recovery_hint = str(ctx.recovery_hint or ctx.block.params.get("_recovery_hint") or "").strip()
        if recovery_hint:
            rag_section = f"{rag_section}\n[Recovery constraint]\n{recovery_hint}\n"
        user_prompt = get_book_prompt(prompts, "outline_user").format(
            chapter_title=chapter_title,
            chapter_summary=chapter_summary or none_label,
            objectives_block=obj_block,
            focus_topic=focus_topic,
            section_role=section_role,
            target_words=target_words,
            rag_section=rag_section,
        )
        try:
            payload = await llm_json(
                user_prompt=user_prompt,
                system_prompt=get_book_prompt(prompts, "outline_system"),
                max_tokens=900,
                temperature=0.4,
                language=ctx.language,
                expected_key="subsections",
                reasoning_effort="none",
            )
        except Exception as exc:
            logger.warning(f"SectionGenerator outline LLM failed: {exc}")
            return _fallback_outline(focus_topic, objectives, target_words, ctx.language)

        if not isinstance(payload, dict):
            return _fallback_outline(focus_topic, objectives, target_words, ctx.language)

        subs_raw = payload.get("subsections")
        if not isinstance(subs_raw, list) or not subs_raw:
            return _fallback_outline(focus_topic, objectives, target_words, ctx.language)

        subs: list[dict[str, Any]] = []
        for item in subs_raw[:6]:
            if not isinstance(item, dict):
                continue
            heading = _clip(str(item.get("heading") or ""), 80)
            if not heading:
                continue
            role = str(item.get("role") or "core").strip().lower()
            source_ids = item.get("source_item_ids")
            try:
                tw = int(item.get("target_words") or _DEFAULT_SUBSECTION_WORDS)
            except (TypeError, ValueError):
                tw = _DEFAULT_SUBSECTION_WORDS
            tw = max(160, min(520, tw))
            subs.append(
                {
                    "heading": heading,
                    "role": role,
                    "focus": _clip(str(item.get("focus") or ""), 240),
                    "target_words": tw,
                    "source_item_ids": source_ids if isinstance(source_ids, list) else None,
                }
            )
        if not subs:
            return _fallback_outline(focus_topic, objectives, target_words, ctx.language)

        return {
            "intro": _clip(str(payload.get("intro") or ""), 600),
            "subsections": subs,
            "key_takeaway": _clip(str(payload.get("key_takeaway") or ""), 400),
        }

    # ------------------------------------------------------------------ #
    # Pass 2
    # ------------------------------------------------------------------ #

    async def _fill_subsection(
        self,
        *,
        ctx: BlockContext,
        chapter_title: str,
        section_focus: str,
        outline_intro: str,
        sub: dict[str, Any],
        chunks: list[SourceChunk],
        obligation_context: str = "",
    ) -> str:
        heading = sub.get("heading") or ""
        role = sub.get("role") or "core"
        focus = sub.get("focus") or ""
        target_words = int(sub.get("target_words") or _DEFAULT_SUBSECTION_WORDS)

        # Pick chunks whose query / text overlaps the heading or focus.
        haystack = f"{heading} {focus}".lower()
        slice_chunks: list[SourceChunk] = []
        for ch in chunks:
            text = (ch.text or "").lower()
            tokens_match = sum(1 for tok in haystack.split() if len(tok) > 3 and tok in text)
            if tokens_match:
                slice_chunks.append(ch)
            if len(slice_chunks) >= 3:
                break
        if not slice_chunks:
            slice_chunks = chunks[:2]

        evidence_block = ""
        if slice_chunks:
            evidence_block = "\n".join(
                f"- {_clip(c.text or '', 900 if (c.metadata or {}).get('item_id') else 320)}"
                for c in slice_chunks
            )

        prompts = load_book_prompts("section", ctx.language)
        none_label = _none_label(ctx.language)
        same_as_heading = "(同标题)" if ctx.language == "zh" else "(same as heading)"
        evidence_section = f"\nReference evidence:\n{evidence_block}\n" if evidence_block else ""
        if obligation_context:
            evidence_section = (
                f"\nMandatory source items assigned to this subsection (preserve EVERY subpart, number, condition, unit, answer, and verification step of each assigned item):\n"
                f"{obligation_context}\n"
                + evidence_section
            )
        recovery_hint = str(ctx.recovery_hint or ctx.block.params.get("_recovery_hint") or "").strip()
        if recovery_hint:
            evidence_section = f"{evidence_section}\n[Recovery constraint]\n{recovery_hint}\n"
        user_prompt = get_book_prompt(prompts, "subsection_user").format(
            chapter_title=chapter_title,
            section_focus=section_focus,
            outline_intro=outline_intro or none_label,
            heading=heading,
            role=role,
            focus=focus or same_as_heading,
            target_words=target_words,
            evidence_section=evidence_section,
        )
        try:
            body = await llm_text(
                user_prompt=user_prompt,
                system_prompt=get_book_prompt(prompts, "subsection_system"),
                max_tokens=_subsection_token_budget(target_words),
                temperature=0.5,
                language=ctx.language,
                reasoning_effort="none",
            )
        except Exception as exc:
            logger.warning(f"SectionGenerator subsection LLM failed: {exc}")
            raise GenerationFailure("LLM failed to generate visible subsection content.") from exc
        body = body.strip()
        if not body:
            raise GenerationFailure("LLM returned no visible subsection content.")
        if not body.startswith("###"):
            body = f"### {heading}\n\n{body}"
        return body

    async def _repair_preserving(
        self,
        *,
        ctx: BlockContext,
        original_payload: dict[str, Any],
        recovery_hint: str,
        rag_context: str,
        rag_anchors: list[SourceAnchor],
        used_rag: bool,
        ob_meta: dict[str, Any],
    ) -> tuple[dict[str, Any], list[SourceAnchor], dict[str, Any]]:
        """Perform a single localized, content-preserving repair on an existing section."""
        original_subs = original_payload.get("subsections") or []
        allow_bridge_edit = bool(ctx.block.params.get("_allow_bridge_edit"))
        adjacent_outline = ctx.block.params.get("_adjacent_outline") if allow_bridge_edit else None
        editable: dict[str, Any] = {
            "intro": str(original_payload.get("intro") or ""),
            "subsections": [
                {
                    "index": idx,
                    "heading": str(sub.get("heading") or ""),
                    "focus": str(sub.get("focus") or ""),
                    "body": str(sub.get("body") or ""),
                }
                for idx, sub in enumerate(original_subs)
                if isinstance(sub, dict)
            ],
            "key_takeaway": str(original_payload.get("key_takeaway") or ""),
        }
        bridge_schema = ""
        bridge_rule = ""
        if allow_bridge_edit:
            editable["bridge_text"] = str(original_payload.get("bridge_text") or "")
            bridge_schema = ', "bridge_text": string'
            bridge_rule = (
                "\n6. Because bridge_text is explicitly targeted, you may revise ONLY bridge_text "
                "so it accurately describes the transition grounded in the actual section content and adjacent blocks "
                f"(adjacent outline: {json.dumps(adjacent_outline or {}, ensure_ascii=False)}). "
                "Keep intro, subsections, and key_takeaway VERBATIM and do NOT introduce unsupported factual claims."
            )
        orig_json = json.dumps(editable, ensure_ascii=False)
        system_prompt = (
            "You are performing a surgical academic repair on an existing textbook section. "
            "Output STRICT JSON with keys: {\"intro\": string, \"subsections\": [{\"index\": int, "
            f"\"heading\": string, \"body\": string}}], \"key_takeaway\": string{bridge_schema}}}. "
            "RULES:\n"
            "1. Make the SMALLEST localized addition or correction needed to satisfy the recovery constraint.\n"
            "2. Preserve EVERY existing valid sentence, formula, number, condition, worked example, "
            "table, ASCII figure, exercise, answer, heading, intro, and key_takeaway VERBATIM. "
            "Do NOT paraphrase, summarize, reorder, shorten, or delete existing valid teaching content.\n"
            "3. Only replace text if the recovery constraint explicitly identifies a mathematical error, typo, "
            "or malformed equation/system containing prose (replace that malformed equation directly in place — "
            "do NOT leave the broken system behind and do NOT append a duplicate example). "
            "Preserve each subsection's target problem entities, variables, quantities, units, and focus exclusions; "
            "NEVER substitute equations or numbers from a different or neighboring worked example in [Source evidence]. "
            "Keep all LaTeX delimiters (\\[...\\], \\(...\\), \\begin{cases}...\\end{cases}) strictly balanced.\n"
            "4. Keep all original subsection indices in order. You may append a new subsection object only if "
            "the missing content cannot fit inline in an existing subsection.\n"
            "5. If the existing section already fully satisfies the recovery constraint, return it unchanged."
            f"{bridge_rule}"
        )
        evidence_section = f"\n[Source evidence]\n{_clip(rag_context, 5000)}\n" if rag_context else ""
        user_prompt = (
            f"[Recovery constraint]\n{recovery_hint}\n"
            f"{evidence_section}\n"
            f"[Authoritative original section JSON]\n{orig_json}\n\n"
            "Return the minimally updated JSON only."
        )
        try:
            updated = await llm_json(
                user_prompt=user_prompt,
                system_prompt=system_prompt,
                max_tokens=min(8000, max(2400, int(len(orig_json) * 1.4))),
                temperature=0.0,
                language=ctx.language,
                expected_key="subsections",
                reasoning_effort="none",
            )
        except Exception as exc:
            logger.warning(f"SectionGenerator localized repair LLM failed: {exc}")
            raise GenerationFailure("LLM failed to repair section content.") from exc

        if not isinstance(updated, dict) or not isinstance(updated.get("subsections"), list) or not updated["subsections"]:
            raise GenerationFailure("LLM returned invalid localized section repair.")

        merged = copy.deepcopy(original_payload)
        returned_intro = updated.get("intro")
        if isinstance(returned_intro, str) and returned_intro.strip():
            merged["intro"] = returned_intro.strip()
        returned_takeaway = updated.get("key_takeaway")
        if isinstance(returned_takeaway, str) and returned_takeaway.strip():
            merged["key_takeaway"] = returned_takeaway.strip()

        by_index: dict[int, dict[str, Any]] = {}
        appended: list[dict[str, Any]] = []
        for pos, item in enumerate(updated["subsections"]):
            if not isinstance(item, dict):
                continue
            raw_idx = item.get("index")
            if isinstance(raw_idx, int) and 0 <= raw_idx < len(original_subs):
                by_index[raw_idx] = item
            elif raw_idx is None and pos < len(original_subs):
                by_index[pos] = item
            else:
                heading = str(item.get("heading") or "").strip()
                body = str(item.get("body") or "").strip()
                if heading and body:
                    appended.append(
                        {
                            "heading": heading,
                            "role": "application",
                            "focus": "",
                            "body": body if body.startswith("###") else f"### {heading}\n\n{body}",
                            "target_words": _DEFAULT_SUBSECTION_WORDS,
                        }
                    )

        merged_subs: list[dict[str, Any]] = []
        for idx, orig_sub in enumerate(original_subs):
            if not isinstance(orig_sub, dict):
                continue
            entry = copy.deepcopy(orig_sub)
            patch = by_index.get(idx)
            if patch is not None:
                heading = patch.get("heading")
                if isinstance(heading, str) and heading.strip():
                    entry["heading"] = heading.strip()
                body = patch.get("body")
                if isinstance(body, str) and body.strip():
                    entry["body"] = body.strip()
            merged_subs.append(entry)
        merged_subs.extend(appended)
        merged["subsections"] = merged_subs
        if allow_bridge_edit:
            new_bridge = str(updated.get("bridge_text") or "").strip()
            if new_bridge:
                merged["bridge_text"] = new_bridge

        anchors = list(ctx.block.source_anchors or [])
        seen = {(a.kind, a.ref, a.chunk_id, a.item_id) for a in anchors}
        for anchor_obj in rag_anchors:
            key = (anchor_obj.kind, anchor_obj.ref, anchor_obj.chunk_id, anchor_obj.item_id)
            if key not in seen:
                anchors.append(anchor_obj)
                seen.add(key)

        metadata = {
            "subsection_count": len(merged_subs),
            "used_rag": used_rag,
            "kb": ctx.primary_kb,
            "obligation_context": ob_meta,
            "recovery_mode": "localized_preserving",
        }
        return merged, anchors[:8], metadata


# ─────────────────────────────────────────────────────────────────────────────
# Fallback outline when the LLM call fails
# ─────────────────────────────────────────────────────────────────────────────


def _fallback_outline(
    focus_topic: str,
    objectives: list[str],
    target_words: int,
    language: str,
) -> dict[str, Any]:
    if language == "zh":
        roles = [
            ("核心定义", "core"),
            ("典型例子", "example"),
            ("应用 / 比较", "application"),
        ]
        intro = f"本节围绕“{focus_topic}”展开。"
        takeaway = "记住核心定义，并能在例子中识别其应用。"
    else:
        roles = [
            ("Core idea", "core"),
            ("Worked example", "example"),
            ("Applications & contrasts", "application"),
        ]
        intro = f"This section unpacks **{focus_topic}** in three steps."
        takeaway = "Hold on to the definition, then recognise it in real cases."

    per = max(220, target_words // len(roles))
    subs = [
        {
            "heading": h,
            "role": r,
            "focus": (objectives[i] if i < len(objectives) else focus_topic),
            "target_words": per,
        }
        for i, (h, r) in enumerate(roles)
    ]
    return {
        "intro": intro,
        "subsections": subs,
        "key_takeaway": takeaway,
    }


__all__ = ["SectionGenerator", "build_obligation_context"]
