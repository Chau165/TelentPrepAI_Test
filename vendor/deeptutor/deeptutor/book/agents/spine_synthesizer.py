"""
SpineSynthesizer
================

Stage 2 of the BookEngine pipeline (replaces the legacy ``SpineAgent``).

Implements a multi-round **Draft → Critique → Revise** reasoning loop driven
by an ``ExplorationReport`` produced by ``SourceExplorer``. The synthesiser
emits *both* a chapter ``Spine`` AND a directed ``ConceptGraph`` in a single
shot so the two stay in sync.

Pipeline (default ``max_rounds=2``):

1. **Draft** — one LLM call that produces ``{concept_graph, chapters}``.
2. **Critique** — second LLM call that checks coverage / ordering / cycles
   and returns ``{issues, verdict}``.
3. **Revise** — third LLM call that incorporates the critique.

If any LLM call fails, the synthesiser returns the last valid draft (or a
minimal fallback) so the pipeline never blocks.

After the LLM rounds, deterministic post-processing applies:

- **Topological sort** of chapters by ``covers`` + concept-graph dependencies.
- **Cycle removal** in the concept graph (drops the lowest-rationale edge).
- **Coverage padding** — concepts with no covering chapter are attached to
  the most relevant existing chapter (Jaccard over labels).
"""

from __future__ import annotations

from collections import defaultdict
from collections.abc import Awaitable, Callable
import logging
from typing import Any

from deeptutor.book.generation_context import BookAgent
from deeptutor.services.llm.structured_retry import json_with_reasoning_retry
from deeptutor.services.llm.types import StreamOutcome

from ..models import (
    BookProposal,
    Chapter,
    ConceptEdge,
    ConceptGraph,
    ConceptNode,
    ContentType,
    AcademicTaxonomyProposal,
    TaxonomySkillProposal,
    ExplorationReport,
    SourceAnchor,
    Spine,
)

logger = logging.getLogger(__name__)


def _clip(text: str, limit: int) -> str:
    text = (text or "").strip()
    if len(text) <= limit:
        return text
    return text[:limit].rstrip() + "…"


def _slug(text: str) -> str:
    cleaned = "".join(ch.lower() if ch.isalnum() else "_" for ch in (text or "").strip())
    while "__" in cleaned:
        cleaned = cleaned.replace("__", "_")
    return cleaned.strip("_")[:48] or "concept"


_FALLBACK_SYSTEM = (
    "Design BOTH a concept_graph and a chapter spine. "
    'Output JSON with keys {"concept_graph": {"nodes":[...], "edges":[...]}, '
    '"chapters": [...]}.'
)
_FALLBACK_USER = "Proposal:\n{proposal_block}\n\nExploration:\n{exploration_summary}"


# ─────────────────────────────────────────────────────────────────────────────
# Agent
# ─────────────────────────────────────────────────────────────────────────────


class SpineSynthesizer(BookAgent):
    """Draft → Critique → Revise spine designer with concept-graph output."""

    def __init__(
        self,
        api_key: str | None = None,
        base_url: str | None = None,
        api_version: str | None = None,
        language: str = "en",
        # None, not "openai": BaseAgent falls back to the configured
        # provider only when this is falsy. Hard-coding it forced every
        # user onto the OpenAI wire format. Matches the pattern in
        # deeptutor/agents/research/pipeline.py:403.
        binding: str | None = None,
        *,
        max_rounds: int = 2,
    ) -> None:
        super().__init__(
            module_name="book",
            agent_name="spine_synthesizer",
            api_key=api_key,
            base_url=base_url,
            api_version=api_version,
            language=language,
            binding=binding,
        )
        self.max_rounds = max(1, max_rounds)

    # ------------------------------------------------------------------ #
    # Public API
    # ------------------------------------------------------------------ #

    async def process(self, *args: Any, **kwargs: Any) -> Spine:
        """``BaseAgent.process`` adapter — forwards to :meth:`synthesize`."""
        return await self.synthesize(*args, **kwargs)

    async def synthesize(
        self,
        *,
        book_id: str,
        proposal: BookProposal,
        exploration: ExplorationReport | None,
        on_round: Callable[[str, dict[str, Any]], Awaitable[None] | None] | None = None,
        source_manifests: list[dict[str, Any]] | None = None,
    ) -> Spine:
        proposal_block = self._render_proposal(proposal)
        exploration_summary = (exploration.summary if exploration else "") or "(none)"
        candidate_concepts_text = (
            ", ".join(exploration.candidate_concepts)
            if exploration and exploration.candidate_concepts
            else "(none)"
        )
        chunks_block = self._render_chunks(exploration)
        # Source-first: danh mục bắt buộc từ tệp gốc đi vào prompt lập kế hoạch
        # trước mọi suy luận của LLM, không phụ thuộc may rủi của truy hồi.
        if source_manifests is None and exploration is not None:
            source_manifests = list(getattr(exploration, "source_manifests", []) or [])
        if source_manifests:
            from ..source_manifest import render_manifest_block, required_topics

            chunks_block = (
                chunks_block
                + "\n\n[Required source items — every listed exercise/example/formula/objective "
                "MUST be covered by a chapter; preserve all givens, requested outputs and units]\n"
                + render_manifest_block(source_manifests)
            )
            topics = sorted(required_topics(source_manifests))
            if topics:
                proposal_block += (
                    "\nMandatory instructional topics from the PDF: " + "; ".join(topics)
                    + ". For EACH topic explicitly name it in chapter learning_objectives AND "
                    "taxonomy.skills with grounded objectives. Teach the methods and worked examples "
                    "before the corresponding exercise. Keep all topics on revision. Group related topics "
                    "where appropriate; estimated chapter count is flexible."
                )

        # ── Round 1: Draft ─────────────────────────────────────────────
        draft = await self._draft(
            proposal_block=proposal_block,
            exploration_summary=exploration_summary,
            candidate_concepts_text=candidate_concepts_text,
            chunks_block=chunks_block,
        )
        if on_round:
            await _maybe_await(on_round("draft", draft))

        current = draft

        # ── Round 2+: Critique → Revise ───────────────────────────────
        for round_idx in range(1, self.max_rounds):
            critique = await self._critique(
                proposal_block=proposal_block,
                exploration_summary=exploration_summary,
                draft=current,
            )
            if on_round:
                await _maybe_await(on_round(f"critique_{round_idx}", critique))

            verdict = str(critique.get("verdict") or "").lower()
            issues = critique.get("issues") or []
            if verdict == "ok" or not issues:
                break

            revised = await self._revise(
                proposal_block=proposal_block,
                draft=current,
                critique=critique,
            )
            if revised:
                current = revised
                if on_round:
                    await _maybe_await(on_round(f"revise_{round_idx}", current))

        # Validate the original draft and each of at most three revisions.
        for attempt in range(4):
            try:
                return self._materialise(
                    book_id=book_id,
                    proposal=proposal,
                    payload=current,
                    exploration=exploration,
                    source_manifests=source_manifests or [],
                )
            except ValueError as exc:
                # Bản nháp vẫn không hợp lệ (chu trình/tiên quyết ngữ nghĩa):
                # cho LLM sửa tường minh với lỗi cụ thể, tối đa 3 lượt.
                # Không lặng lẽ xóa cạnh hay giữ thứ tự sai như hành vi cũ.
                if attempt == 3:
                    raise
                revised = await self._revise(
                    proposal_block=proposal_block,
                    draft=current,
                    critique={"issues": [str(exc)], "verdict": "revise"},
                )
                if not revised:
                    raise
                if on_round:
                    await _maybe_await(on_round(f"revise_materialise_{attempt}", revised))
                current = revised
        raise AssertionError("unreachable")

    # ------------------------------------------------------------------ #
    # Round helpers
    # ------------------------------------------------------------------ #

    async def _draft(
        self,
        *,
        proposal_block: str,
        exploration_summary: str,
        candidate_concepts_text: str,
        chunks_block: str,
    ) -> dict[str, Any]:
        system_prompt = self.get_prompt("draft_system") or _FALLBACK_SYSTEM
        user_template = self.get_prompt("draft_user") or _FALLBACK_USER
        user_prompt = user_template.format(
            proposal_block=proposal_block,
            exploration_summary=exploration_summary,
            candidate_concepts=candidate_concepts_text,
            chunks_block=chunks_block,
        )
        return await self._call_json(
            system_prompt=system_prompt,
            user_prompt=user_prompt,
            stage="spine_draft",
            expected_key="chapters",
        )

    async def _critique(
        self,
        *,
        proposal_block: str,
        exploration_summary: str,
        draft: dict[str, Any],
    ) -> dict[str, Any]:
        system_prompt = self.get_prompt("critique_system")
        user_template = self.get_prompt("critique_user")
        if not system_prompt or not user_template:
            return {"issues": [], "verdict": "ok"}
        user_prompt = user_template.format(
            proposal_block=proposal_block,
            exploration_summary=exploration_summary,
            draft_block=_clip(_safe_json(draft), 16000),
        )
        result = await self._call_json(
            system_prompt=system_prompt,
            user_prompt=user_prompt,
            stage="spine_critique",
        )
        if not isinstance(result, dict):
            result = {"issues": [], "verdict": "ok"}
        return result

    async def _revise(
        self,
        *,
        proposal_block: str,
        draft: dict[str, Any],
        critique: dict[str, Any],
    ) -> dict[str, Any]:
        system_prompt = self.get_prompt("revise_system")
        user_template = self.get_prompt("revise_user")
        if not system_prompt or not user_template:
            return {}
        user_prompt = user_template.format(
            proposal_block=proposal_block,
            critique_block=_clip(_safe_json(critique), 2400),
            draft_block=_clip(_safe_json(draft), 16000),
        )
        return await self._call_json(
            system_prompt=system_prompt,
            user_prompt=user_prompt,
            stage="spine_revise",
            expected_key="chapters",
        )

    async def _call_json(
        self,
        *,
        system_prompt: str,
        user_prompt: str,
        stage: str,
        expected_key: str | None = None,
    ) -> dict[str, Any]:
        from deeptutor.services.prompt.language import language_directive

        system_prompt = system_prompt.rstrip() + language_directive(self.language)

        async def _run(reasoning_effort: str | None) -> str:
            # Collect the whole stream before parsing. Its terminal reason
            # distinguishes a capped, repairable fragment from a finished JSON
            # object; accepting that fragment can silently lose chapters.
            outcome = StreamOutcome()
            chunks: list[str] = []
            async for chunk in self.stream_llm(
                user_prompt=user_prompt,
                system_prompt=system_prompt,
                response_format={"type": "json_object"},
                stage=stage,
                reasoning_effort=reasoning_effort,
                outcome=outcome,
            ):
                chunks.append(chunk)
            if outcome.truncated:
                return ""
            return "".join(chunks)

        try:
            # A reasoning model can spend the whole budget thinking and return
            # nothing to parse; the retry asks the same question with thinking
            # turned down rather than letting the spine silently degrade to a
            # single "Overview" chapter (#1316).
            return await json_with_reasoning_retry(
                _run,
                expected_key=expected_key,
                logger_instance=self.logger,
            )
        except Exception as exc:
            logger.warning(f"SpineSynthesizer LLM call ({stage}) failed: {exc}")
            return {}

    # ------------------------------------------------------------------ #
    # Materialise: payload → Spine + ConceptGraph (with validation)
    # ------------------------------------------------------------------ #

    def _materialise(
        self,
        *,
        book_id: str,
        proposal: BookProposal,
        payload: dict[str, Any],
        exploration: ExplorationReport | None,
        source_manifests: list[dict[str, Any]] | None = None,
    ) -> Spine:
        raw_graph = self._coerce_graph(payload.get("concept_graph"))
        chapters_raw = payload.get("chapters")
        chapters = self._coerce_chapters(chapters_raw, raw_graph)

        if not chapters:
            chapters = [
                Chapter(
                    title=f"{proposal.title} – Overview",
                    learning_objectives=[
                        "Understand the scope of this book",
                        "Identify the key topics it will cover",
                    ],
                    content_type=ContentType.THEORY,
                    summary=proposal.description or "Overview chapter.",
                    order=0,
                )
            ]

        # ── Validation passes (uses the raw LLM concept graph) ────────
        raw_graph = _remove_cycles(raw_graph)
        raw_graph = _ensure_full_coverage(chapters, raw_graph)
        # Never silently clear chapter prerequisites to hide a cycle.
        # _topological_sort raises ValueError with a diagnostic cycle path so
        # the caller triggers explicit regeneration or human review.
        chapters = _topological_sort(chapters, raw_graph)

        for idx, chapter in enumerate(chapters):
            chapter.order = idx

        # ── Kiểm định tiên quyết ngữ nghĩa (không chỉ DAG) ────────────
        if source_manifests is None and exploration is not None:
            source_manifests = list(getattr(exploration, "source_manifests", []) or [])
        from ..prerequisites import hints_from_manifest, validate_prerequisites

        prerequisite_audit = validate_prerequisites(
            chapters,
            concept_graph=raw_graph,
            hints=hints_from_manifest(source_manifests or []),
        )
        if not prerequisite_audit["valid"]:
            details = "; ".join(v["detail"] for v in prerequisite_audit["violations"][:4])
            raise ValueError(f"Semantic prerequisite violation: {details}")

        # ── Gán duy nhất một chương chủ sở hữu cho từng mục nguồn ──────
        if source_manifests:
            from ..source_manifest import anchor_for_item, assign_canonical_owners, required_topics, teaches_topic

            missing = [topic for topic in sorted(required_topics(source_manifests))
                       if not any(teaches_topic(ch, topic) for ch in chapters if ch.content_type != ContentType.OVERVIEW)]
            if missing:
                raise ValueError(
                    "Missing PDF topics: " + "; ".join(missing) +
                    ". Preserve existing topics and add explicit learning_objectives and taxonomy.skills "
                    "with objectives for each missing topic, including its worked examples and exercises."
                )
            ownership = assign_canonical_owners(chapters, source_manifests)
            owner_lookup = {
                iid: meta["primary_owner_chapter_id"]
                for iid, meta in (ownership.get("owners") or {}).items()
            }
            by_id: dict[str, dict[str, Any]] = {}
            for manifest in source_manifests:
                for item in manifest.get("items", []):
                    by_id[item["id"]] = item
            for chapter in chapters:
                chapter.__pydantic_extra__ = chapter.__pydantic_extra__ or {}
                chapter.__pydantic_extra__["item_owners"] = {
                    iid: owner_lookup[iid] for iid in chapter.source_item_ids if iid in owner_lookup
                }
                chapter.__pydantic_extra__["ownership_conflicts"] = [
                    c for c in (ownership.get("conflicts") or [])
                    if c.get("item_id") in chapter.source_item_ids
                ]
                extra_anchors = [
                    SourceAnchor(**anchor_for_item(by_id[iid], kb_name=by_id[iid].get("kb_name", "")))
                    for iid in chapter.source_item_ids[:6] if iid in by_id
                ]
                if extra_anchors:
                    chapter.source_anchors = (extra_anchors + list(chapter.source_anchors))[:8]
                from ..source_manifest import resolve_anchor_identity
                chapter.source_anchors = [SourceAnchor(**resolve_anchor_identity(a.model_dump(), source_manifests))
                                          for a in chapter.source_anchors]

        # ── Build a chapter-level mind map for the Overview page ──────
        # The raw concept graph served its purpose (topological ordering).
        # The user-facing graph should map 1-to-1 with chapters so the
        # Overview concept map reads like a mind map of the book.
        chapter_map = _build_chapter_map(
            chapters,
            raw_graph,
            book_title=proposal.title,
        )

        return Spine(
            book_id=book_id,
            chapters=chapters,
            concept_graph=chapter_map,
            dependency_evidence=raw_graph.model_dump(),
            exploration_summary=(exploration.summary if exploration else ""),
            source_manifests=list(source_manifests or []),
            source_manifest=(source_manifests[0] if source_manifests and len(source_manifests) == 1 else {}),
            prerequisite_audit=prerequisite_audit,
        )

    # ------------------------------------------------------------------ #
    # Coercers
    # ------------------------------------------------------------------ #

    @staticmethod
    def _coerce_graph(raw: Any) -> ConceptGraph:
        if not isinstance(raw, dict):
            return ConceptGraph()
        nodes_raw = raw.get("nodes") or []
        edges_raw = raw.get("edges") or []

        nodes: list[ConceptNode] = []
        seen_ids: set[str] = set()
        for item in nodes_raw if isinstance(nodes_raw, list) else []:
            if not isinstance(item, dict):
                continue
            label = _clip(str(item.get("label") or ""), 80)
            if not label:
                continue
            nid = _slug(str(item.get("id") or label))
            if nid in seen_ids:
                raise ValueError(f"Duplicate concept alias: {nid}")
            if not nid:
                continue
            seen_ids.add(nid)
            try:
                weight = float(item.get("weight", 1.0))
            except (TypeError, ValueError):
                weight = 1.0
            nodes.append(
                ConceptNode(
                    id=nid,
                    label=label,
                    description=_clip(str(item.get("description") or ""), 240),
                    weight=max(0.05, min(1.0, weight)),
                )
            )

        edges: list[ConceptEdge] = []
        seen_edges: set[tuple[str, str, str]] = set()
        for item in edges_raw if isinstance(edges_raw, list) else []:
            if not isinstance(item, dict):
                continue
            src = _slug(str(item.get("src") or ""))
            dst = _slug(str(item.get("dst") or ""))
            if (not str(item.get("src") or "").strip() or not str(item.get("dst") or "").strip()
                    or src == dst or src not in seen_ids or dst not in seen_ids) and str(
                item.get("relation") or "depends_on"
            ).strip().lower() not in ("extends", "related"):
                raise ValueError(f"Invalid prerequisite: {src} -> {dst}")
            if not src or not dst or src == dst:
                continue
            if src not in seen_ids or dst not in seen_ids:
                continue
            relation = str(item.get("relation") or "depends_on").strip().lower()
            relation = {"requires_before":"depends_on", "related_to":"related",
                        "recommended_sequence":"related"}.get(relation, relation)
            if relation not in {"depends_on", "extends", "related"}:
                raise ValueError(f"Unknown concept relation: {relation}")
            key = (src, dst, relation)
            if key in seen_edges:
                continue
            seen_edges.add(key)
            edges.append(
                ConceptEdge(
                    src=src,
                    dst=dst,
                    relation=relation,
                    rationale=_clip(str(item.get("rationale") or ""), 240),
                )
            )

        return ConceptGraph(nodes=nodes, edges=edges)

    @staticmethod
    def _coerce_chapters(raw: Any, graph: ConceptGraph) -> list[Chapter]:
        if not isinstance(raw, list):
            return []
        node_ids = {n.id for n in graph.nodes}
        chapters: list[Chapter] = []
        seen_titles: set[str] = set()
        for item in raw:
            if not isinstance(item, dict):
                continue
            title = _clip(str(item.get("title") or ""), 160)
            if title.lower() in seen_titles:
                raise ValueError(f"Duplicate chapter alias: {title}")
            if not title:
                continue
            seen_titles.add(title.lower())

            objectives_raw = item.get("learning_objectives") or []
            if not isinstance(objectives_raw, list):
                objectives_raw = []
            objectives = [_clip(str(o), 200) for o in objectives_raw if str(o or "").strip()][:6]

            taxonomy_raw = item.get("taxonomy")
            taxonomy = None
            if isinstance(taxonomy_raw, dict):
                skills_raw = taxonomy_raw.get("skills") or []
                if not isinstance(skills_raw, list):
                    skills_raw = []
                skills = [
                    TaxonomySkillProposal(
                        name=_clip(str(skill.get("name") or ""), 200),
                        objectives=[_clip(str(objective), 200)
                                    for objective in (skill.get("objectives") or [])
                                    if str(objective or "").strip()][:20]
                            if isinstance(skill.get("objectives") or [], list) else [],
                    )
                    for skill in skills_raw[:20]
                    if isinstance(skill, dict) and str(skill.get("name") or "").strip()
                ]
                taxonomy = AcademicTaxonomyProposal(
                    domain=_clip(str(taxonomy_raw.get("domain") or ""), 150),
                    topic=_clip(str(taxonomy_raw.get("topic") or ""), 150),
                    skills=skills,
                )

            anchors_raw = item.get("source_anchors") or []
            anchors: list[SourceAnchor] = []
            if isinstance(anchors_raw, list):
                for anchor_item in anchors_raw[:6]:
                    if not isinstance(anchor_item, dict):
                        continue
                    # ref không được chứa đường dẫn tuyệt đối của máy sinh sách.
                    safe_ref = (
                        str(anchor_item.get("ref") or "").replace("\\", "/").split("/")[-1]
                    )
                    anchors.append(
                        SourceAnchor(
                            kind=_clip(str(anchor_item.get("kind") or "manual"), 32),
                            kb_name=_clip(str(anchor_item.get("kb_name") or ""), 120),
                            ref=_clip(safe_ref, 200),
                            snippet=_clip(str(anchor_item.get("snippet") or ""), 300),
                            quote=_clip(str(anchor_item.get("quote") or ""), 700),
                            pdf_page=anchor_item.get("pdf_page") if isinstance(anchor_item.get("pdf_page"), int) else None,
                            chunk_id=_clip(str(anchor_item.get("chunk_id") or ""), 200),
                            item_id=_clip(str(anchor_item.get("item_id") or ""), 200),
                            document_id=_clip(str(anchor_item.get("document_id") or safe_ref), 200),
                            document_sha256=_clip(str(anchor_item.get("document_sha256") or ""), 64),
                            source_document_sha256=_clip(
                                str(anchor_item.get("source_document_sha256") or anchor_item.get("document_sha256") or ""), 64),
                            origin=_clip(str(anchor_item.get("origin") or ""), 32),
                            verification_status=_clip(str(anchor_item.get("verification_status") or ""), 32),
                        )
                    )

            content_type = ContentType.THEORY
            try:
                content_type = ContentType(
                    str(item.get("content_type") or "theory").strip().lower()
                )
            except ValueError:
                content_type = ContentType.THEORY
            if content_type == ContentType.OVERVIEW:
                # Overview is reserved for engine-injected first chapter.
                content_type = ContentType.THEORY

            prereq_raw = item.get("prerequisites") or []
            prerequisites = (
                [_clip(str(p), 160) for p in prereq_raw if str(p or "").strip()]
                if isinstance(prereq_raw, list)
                else []
            )

            covers_raw = item.get("covers") or []
            covers = []
            if isinstance(covers_raw, list):
                for c in covers_raw:
                    cid = _slug(str(c or ""))
                    if cid and cid in node_ids and cid not in covers:
                        covers.append(cid)

            chapter = Chapter(
                title=title,
                learning_objectives=objectives,
                taxonomy=taxonomy,
                content_type=content_type,
                source_anchors=anchors,
                prerequisites=prerequisites,
                summary=_clip(str(item.get("summary") or ""), 400),
            )
            # Stash covered concept ids on the chapter (extra="allow" enabled).
            chapter.__pydantic_extra__ = chapter.__pydantic_extra__ or {}
            chapter.__pydantic_extra__["covers"] = covers
            chapters.append(chapter)
        return chapters

    # ------------------------------------------------------------------ #
    # Renderers
    # ------------------------------------------------------------------ #

    @staticmethod
    def _render_proposal(proposal: BookProposal) -> str:
        return (
            f"title: {proposal.title}\n"
            f"description: {proposal.description}\n"
            f"scope: {proposal.scope}\n"
            f"target_level: {proposal.target_level}\n"
            f"estimated_chapters: {proposal.estimated_chapters}\n"
            f"rationale: {proposal.rationale}"
        )

    @staticmethod
    def _render_chunks(exploration: ExplorationReport | None) -> str:
        if not exploration or not exploration.chunks:
            return "(no exploration evidence)"
        slice_chunks = sorted(exploration.chunks, key=lambda c: -c.score)[:18]
        lines = []
        for ch in slice_chunks:
            tag = ch.kb_name or ch.source
            lines.append(f"- [{tag}] {_clip(ch.text, 280)}")
        return "\n".join(lines)


# ─────────────────────────────────────────────────────────────────────────────
# Validation helpers
# ─────────────────────────────────────────────────────────────────────────────


def _build_chapter_map(
    chapters: list[Chapter],
    raw_graph: ConceptGraph,
    *,
    book_title: str = "",
) -> ConceptGraph:
    """Derive a chapter-level mind map where each node IS a chapter.

    Edges come from two sources (merged, deduplicated):
    1. Concept-graph ``depends_on`` edges — lifted to chapter level via the
       ``covers`` mapping (chapter A covers prerequisite concept, chapter B
       covers dependent concept → edge A→B).
    2. Explicit ``prerequisites`` on each chapter (matched by title).

    If multiple root chapters exist (no incoming edges) and a *book_title* is
    given, a virtual root node is added to form a connected tree, giving the
    rendered Mermaid diagram a clear mind-map shape.
    """

    # ── Node per chapter ──────────────────────────────────────────────
    slug_of: dict[str, str] = {}  # chapter.id → slug
    title_to_slug: dict[str, str] = {}  # chapter.title.lower() → slug
    concept_to_slug: dict[str, str] = {}  # concept_id → owning chapter slug
    nodes: list[ConceptNode] = []

    for idx, ch in enumerate(chapters):
        slug = _slug(ch.title) or f"ch_{idx}"
        # Ensure uniqueness
        base = slug
        counter = 2
        while slug in {n.id for n in nodes}:
            slug = f"{base}_{counter}"
            counter += 1

        slug_of[ch.id] = slug
        title_to_slug[ch.title.strip().lower()] = slug
        title_to_slug[ch.id.lower()] = slug
        for cid in (ch.__pydantic_extra__ or {}).get("covers") or []:
            concept_to_slug.setdefault(cid, slug)

        nodes.append(
            ConceptNode(
                id=slug,
                label=ch.title,
                description=ch.summary or "",
                weight=1.0,
                chapter_id=ch.id,
            )
        )

    # ── Edges: concept-graph dependencies lifted to chapter level ─────
    seen_edges: set[tuple[str, str]] = set()
    edges: list[ConceptEdge] = []

    for edge in raw_graph.edges:
        if edge.relation != "depends_on":
            continue
        src_slug = concept_to_slug.get(edge.src)
        dst_slug = concept_to_slug.get(edge.dst)
        if not src_slug or not dst_slug or src_slug == dst_slug:
            continue
        pair = (src_slug, dst_slug)
        if pair in seen_edges:
            continue
        seen_edges.add(pair)
        edges.append(
            ConceptEdge(src=src_slug, dst=dst_slug, relation="depends_on", rationale=edge.rationale)
        )

    # ── Edges: explicit prerequisite titles ───────────────────────────
    for ch in chapters:
        dst_slug = slug_of.get(ch.id)
        if not dst_slug:
            continue
        for prereq_title in ch.prerequisites:
            src_slug = title_to_slug.get(prereq_title.strip().lower())
            if not src_slug or src_slug == dst_slug:
                continue
            pair = (src_slug, dst_slug)
            if pair in seen_edges:
                continue
            seen_edges.add(pair)
            edges.append(
                ConceptEdge(src=src_slug, dst=dst_slug, relation="depends_on", rationale="")
            )

    # ── Virtual root for disconnected graphs ──────────────────────────
    incoming = {e.dst for e in edges}
    roots = [n for n in nodes if n.id not in incoming]
    if len(roots) > 1 and book_title:
        root_slug = _slug(book_title) or "book"
        if root_slug in {n.id for n in nodes}:
            root_slug = f"{root_slug}_root"
        root_node = ConceptNode(
            id=root_slug,
            label=book_title,
            description="",
            weight=1.0,
        )
        nodes.insert(0, root_node)
        for rn in roots:
            edges.append(ConceptEdge(src=root_slug, dst=rn.id, relation="related", rationale=""))

    return ConceptGraph(nodes=nodes, edges=edges)


def _remove_cycles(graph: ConceptGraph) -> ConceptGraph:
    """Reject hard cycles with a witness."""
    if not graph.edges:
        return graph

    edges = [e for e in graph.edges]
    node_ids = {n.id for n in graph.nodes}

    def _find_cycle(active_edges: list[ConceptEdge]) -> list[str] | None:
        adj: dict[str, list[str]] = defaultdict(list)
        for e in active_edges:
            if e.relation == "depends_on":
                adj[e.src].append(e.dst)
        color: dict[str, int] = {n: 0 for n in node_ids}
        stack: list[str] = []

        def dfs(node: str) -> list[str] | None:
            color[node] = 1
            stack.append(node)
            for nxt in adj.get(node, []):
                if color.get(nxt) == 1:
                    idx = stack.index(nxt)
                    return stack[idx:] + [nxt]
                if color.get(nxt) == 0:
                    cyc = dfs(nxt)
                    if cyc:
                        return cyc
            stack.pop()
            color[node] = 2
            return None

        for n in list(node_ids):
            if color.get(n) == 0:
                cyc = dfs(n)
                if cyc:
                    return cyc
        return None

    cycle = _find_cycle(edges)
    if cycle:
        raise ValueError("Hard prerequisite cycle: " + " -> ".join(cycle))
    return graph


def _topological_sort(chapters: list[Chapter], graph: ConceptGraph) -> list[Chapter]:
    """Re-order chapters so that ``covers`` follow concept-graph dependencies.

    Resolve exact IDs or unique titles. Preserve soft relations separately.
    """
    if not chapters:
        return chapters

    # Map each concept id → first chapter index that covers it.
    chapter_of: dict[str, int] = {}
    for idx, chapter in enumerate(chapters):
        covers = (chapter.__pydantic_extra__ or {}).get("covers") or []
        for nid in covers:
            chapter_of.setdefault(nid, idx)

    # Build chapter-level dependency graph.
    n = len(chapters)
    chapter_adj: dict[int, set[int]] = defaultdict(set)
    indeg: dict[int, int] = {i: 0 for i in range(n)}
    for edge in graph.edges:
        if edge.relation != "depends_on":
            continue
        src_idx = chapter_of.get(edge.src)
        dst_idx = chapter_of.get(edge.dst)
        if src_idx is None or dst_idx is None or src_idx == dst_idx:
            continue
        if dst_idx in chapter_adj[src_idx]:
            continue
        chapter_adj[src_idx].add(dst_idx)
        indeg[dst_idx] += 1

    aliases = defaultdict(set)
    for i, chapter in enumerate(chapters):
        for alias in (chapter.id, chapter.title):
            aliases[alias.strip().casefold()].add(i)
        # LLM thường đặt slug khái niệm (thay vì tên chương) vào prerequisites:
        # phân giải qua covers/nhãn khái niệm khi khớp duy nhất một chương.
        for nid in (chapter.__pydantic_extra__ or {}).get("covers") or []:
            aliases[str(nid).strip().casefold()].add(i)
    node_by_id = {n.id: n for n in graph.nodes}
    for i, chapter in enumerate(chapters):
        for nid in (chapter.__pydantic_extra__ or {}).get("covers") or []:
            node = node_by_id.get(nid)
            if node is not None and node.label.strip():
                aliases[node.label.strip().casefold()].add(i)
    valid_refs = ", ".join(f"{c.id} ({c.title!r})" for c in chapters)
    for i, chapter in enumerate(chapters):
        for name in chapter.prerequisites:
            matches = aliases[name.strip().casefold()]
            if not matches:
                raise ValueError(
                    f"Unresolved prerequisite: {name!r} -> {chapter.id} ({chapter.title!r}). "
                    f"Valid chapter titles/ids: {valid_refs}"
                )
            if len(matches) > 1:
                colliding = ", ".join(f"{chapters[j].id} ({chapters[j].title!r})" for j in sorted(matches))
                raise ValueError(
                    f"Ambiguous prerequisite: {name!r} -> {chapter.id} ({chapter.title!r}) "
                    f"matches multiple chapters: {colliding}. Use exact chapter id."
                )
            if i in matches:
                raise ValueError(
                    f"Self-prerequisite forbidden: {chapter.id} ({chapter.title!r}) "
                    f"cannot list itself ({name!r}) in prerequisites; remove it."
                )
            source = next(iter(matches))
            if i not in chapter_adj[source]:
                chapter_adj[source].add(i)
                indeg[i] += 1
    for i, chapter in enumerate(chapters):
        chapter.prerequisite_ids = [chapters[j].id for j in range(n) if i in chapter_adj[j]]

    # Kahn — break ties by original order to keep author intent.
    ready = sorted([i for i in range(n) if indeg[i] == 0])
    ordered: list[int] = []
    while ready:
        i = ready.pop(0)
        ordered.append(i)
        for j in sorted(chapter_adj[i]):
            indeg[j] -= 1
            if indeg[j] == 0:
                ready.append(j)
                ready.sort()

    if len(ordered) != n:
        path = []
        i = next(j for j in range(n) if indeg[j])
        while i not in path:
            path.append(i)
            i = next(j for j in range(n) if indeg[j] and i in chapter_adj[j])
        raise ValueError("Chapter cycle: " + " -> ".join(
            f"{chapters[j].id} ({chapters[j].title})" for j in reversed(path[path.index(i):] + [i])
        ) + ". Align chapter prerequisites and concept edges: depends_on goes from prerequisite src "
            "to dependent dst. Use exact earlier chapter titles. Preserve all required topics and skills.")
    return [chapters[i] for i in ordered]


def _ensure_full_coverage(chapters: list[Chapter], graph: ConceptGraph) -> ConceptGraph:
    """Attach uncovered concept nodes to the most relevant chapter (Jaccard)."""
    if not graph.nodes or not chapters:
        return graph

    covered: set[str] = set()
    for ch in chapters:
        for nid in (ch.__pydantic_extra__ or {}).get("covers") or []:
            covered.add(nid)

    def _tokenize(text: str) -> set[str]:
        return {t for t in (text or "").lower().replace("_", " ").split() if len(t) > 1}

    chapter_tokens = [
        _tokenize(f"{ch.title} {ch.summary} {' '.join(ch.learning_objectives)}") for ch in chapters
    ]

    for node in graph.nodes:
        if node.id in covered:
            continue
        node_tokens = _tokenize(f"{node.label} {node.description}")
        if not node_tokens:
            target_idx = 0
        else:
            best_idx = 0
            best_score = -1.0
            for idx, ctoks in enumerate(chapter_tokens):
                if not ctoks:
                    score = 0.0
                else:
                    inter = len(node_tokens & ctoks)
                    union = len(node_tokens | ctoks)
                    score = inter / union if union else 0.0
                if score > best_score:
                    best_idx = idx
                    best_score = score
            target_idx = best_idx

        target = chapters[target_idx]
        target.__pydantic_extra__ = target.__pydantic_extra__ or {}
        covers = list(target.__pydantic_extra__.get("covers") or [])
        if node.id not in covers:
            covers.append(node.id)
        target.__pydantic_extra__["covers"] = covers
        node.chapter_id = target.id
        covered.add(node.id)

    # Fill chapter_id for nodes already covered.
    for ch in chapters:
        for nid in (ch.__pydantic_extra__ or {}).get("covers") or []:
            node = graph.node_by_id(nid)
            if node and not node.chapter_id:
                node.chapter_id = ch.id

    return graph


# ─────────────────────────────────────────────────────────────────────────────
# Misc helpers
# ─────────────────────────────────────────────────────────────────────────────


def _safe_json(payload: Any) -> str:
    import json

    try:
        return json.dumps(payload, ensure_ascii=False)
    except Exception:
        return str(payload)


async def _maybe_await(value: Any) -> None:
    import inspect

    if inspect.isawaitable(value):
        await value


__all__ = ["SpineSynthesizer"]
