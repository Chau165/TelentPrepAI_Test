"""SpineSynthesizer behaviour beyond the raw LLM call.

``test_spine_synthesizer_llm_call.py`` covers the ``_call_json`` seam (retry
efforts, stage labels). This file covers everything around it, with the model
replayed from canned strings through ``BaseAgent.stream_llm``:

- payload → chapter/concept-graph materialisation,
- the draft → critique → revise loop and its ``on_round`` events,
- the fallback paths that keep the pipeline alive on unusable model output,
- the deterministic invariants (chapter count, ordering, clamping).

No product code is imported for its side effects and no real LLM is reached.
"""

from __future__ import annotations

import json
from typing import Any

import pytest
import yaml

from deeptutor.agents.base_agent import BaseAgent
from deeptutor.book.agents.spine_synthesizer import (
    SpineSynthesizer,
    _build_chapter_map,
    _clip,
    _ensure_full_coverage,
    _remove_cycles,
    _slug,
)
from deeptutor.book.models import (
    BookProposal,
    Chapter,
    ConceptEdge,
    ConceptGraph,
    ConceptNode,
    ContentType,
    ExplorationReport,
    SourceChunk,
)
from deeptutor.services.config import loader as loader_module
from deeptutor.services.setup.init import DEFAULT_AGENTS_SETTINGS


@pytest.fixture(autouse=True)
def _agent_settings_home(tmp_path, monkeypatch):
    """``get_agent_params`` requires ``data/user/settings/agents.yaml``.

    Tests must not depend on a runtime home seeded by a real install, so every
    test gets its own tmp home holding the shipped defaults.
    """
    settings_dir = tmp_path / "data" / "user" / "settings"
    settings_dir.mkdir(parents=True)
    (settings_dir / "agents.yaml").write_text(
        yaml.safe_dump(DEFAULT_AGENTS_SETTINGS), encoding="utf-8"
    )
    monkeypatch.setattr(loader_module, "PROJECT_ROOT", tmp_path)


def _replay(monkeypatch: pytest.MonkeyPatch, responses: list[str]) -> list[dict[str, Any]]:
    """Replace ``BaseAgent.stream_llm`` with a scripted replay of ``responses``."""
    calls: list[dict[str, Any]] = []
    stream = iter(responses)

    async def _stream_llm(self: BaseAgent, **kwargs: Any):
        calls.append(kwargs)
        yield next(stream, "")

    monkeypatch.setattr(BaseAgent, "stream_llm", _stream_llm)
    return calls


def _proposal() -> BookProposal:
    return BookProposal(
        title="Linear Algebra",
        description="An undergraduate introduction",
        scope="vectors through eigenvalues",
        target_level="undergraduate",
        estimated_chapters=2,
        rationale="core math for CS students",
    )


def _draft_payload() -> dict[str, Any]:
    return {
        "concept_graph": {
            "nodes": [
                {"id": "vectors", "label": "Vectors", "weight": 1.0},
                {"id": "matrices", "label": "Matrices", "weight": 0.8},
            ],
            "edges": [
                {
                    "src": "vectors",
                    "dst": "matrices",
                    "relation": "depends_on",
                    "rationale": "matrices are built on vectors",
                }
            ],
        },
        "chapters": [
            {
                "title": "Vectors",
                "learning_objectives": ["Add vectors", "Scale vectors"],
                "content_type": "theory",
                "summary": "All about vectors.",
                "covers": ["vectors"],
            },
            {
                "title": "Matrices",
                "learning_objectives": ["Multiply matrices"],
                "content_type": "theory",
                "summary": "All about matrices.",
                "covers": ["matrices"],
            },
        ],
    }


def _critique_prompts() -> dict[str, str]:
    return {
        "critique_system": "Critique the draft spine.",
        "critique_user": (
            "Proposal:\n{proposal_block}\n"
            "Exploration:\n{exploration_summary}\n"
            "Draft:\n{draft_block}"
        ),
        "revise_system": "Revise the draft spine.",
        "revise_user": (
            "Proposal:\n{proposal_block}\nCritique:\n{critique_block}\nDraft:\n{draft_block}"
        ),
    }


def _install_prompts(
    monkeypatch: pytest.MonkeyPatch, agent: SpineSynthesizer, mapping: dict[str, str]
) -> None:
    monkeypatch.setattr(agent, "get_prompt", lambda key, *a, **k: mapping.get(key))


@pytest.mark.asyncio
async def test_new_chapter_anchor_remains_a_candidate(monkeypatch) -> None:
    payload = _draft_payload()
    payload["chapters"][0]["source_anchors"] = [
        {"kind": "kb", "kb_name": "math", "ref": "source.pdf", "snippet": "A relevant source passage."}
    ]
    _replay(monkeypatch, [json.dumps(payload)])
    spine = await SpineSynthesizer(max_rounds=1).synthesize(book_id="bk_1", proposal=_proposal(), exploration=None)
    anchor = spine.chapters[0].source_anchors[0]
    assert anchor.ref == "source.pdf"
    assert anchor.evidence_role == "CANDIDATE_V1"
    assert spine.model_dump()["chapters"][0]["source_anchors"][0]["evidence_role"] == "CANDIDATE_V1"


# ─────────────────────────────────────────────────────────────────────────────
# ① Normal LLM output parsed into the chapter structure
# ─────────────────────────────────────────────────────────────────────────────


@pytest.mark.asyncio
async def test_synthesize_parses_valid_payload_into_chapters(monkeypatch) -> None:
    calls = _replay(monkeypatch, [json.dumps(_draft_payload())])
    events: list[str] = []

    def on_round(name: str, payload: dict[str, Any]) -> None:
        events.append(name)

    exploration = ExplorationReport(
        summary="Themes: linear maps and their algebra.",
        candidate_concepts=["vectors", "matrices"],
        chunks=[
            SourceChunk(source="kb", kb_name="math", text="vectors are linear", score=0.9),
        ],
    )
    spine = await SpineSynthesizer(max_rounds=1).synthesize(
        book_id="bk_1",
        proposal=_proposal(),
        exploration=exploration,
        on_round=on_round,
    )

    assert [c.title for c in spine.chapters] == ["Vectors", "Matrices"]
    assert [c.order for c in spine.chapters] == [0, 1]
    assert spine.chapters[0].learning_objectives == ["Add vectors", "Scale vectors"]
    assert spine.chapters[0].content_type is ContentType.THEORY
    assert spine.chapters[0].summary == "All about vectors."
    assert spine.book_id == "bk_1"
    assert spine.exploration_summary == "Themes: linear maps and their algebra."
    # One call only: max_rounds=1 skips critique/revise.
    assert len(calls) == 1
    # The proposal and exploration renders reached the draft prompt.
    assert "title: Linear Algebra" in calls[0]["user_prompt"]
    assert "(no exploration evidence)" not in calls[0]["user_prompt"]
    assert "- [math] vectors are linear" in calls[0]["user_prompt"]
    # A sync on_round callback is accepted and informed of the draft.
    assert events == ["draft"]
    # The user-facing graph is a chapter-level mind map: one node per chapter,
    # the concept dependency lifted to a chapter edge.
    assert {n.id for n in spine.concept_graph.nodes} == {"vectors", "matrices"}
    vectors = spine.chapters[0]
    matrices = spine.chapters[1]
    nodes_by_id = {n.id: n for n in spine.concept_graph.nodes}
    assert nodes_by_id["vectors"].chapter_id == vectors.id
    assert nodes_by_id["matrices"].chapter_id == matrices.id
    assert [(e.src, e.dst, e.relation) for e in spine.concept_graph.edges] == [
        ("vectors", "matrices", "depends_on")
    ]


@pytest.mark.asyncio
async def test_process_adapter_forwards_to_synthesize(monkeypatch) -> None:
    calls = _replay(monkeypatch, [json.dumps(_draft_payload())])

    spine = await SpineSynthesizer(max_rounds=1).process(
        book_id="bk_2",
        proposal=_proposal(),
        exploration=None,
    )

    assert [c.title for c in spine.chapters] == ["Vectors", "Matrices"]
    assert len(calls) == 1


# ─────────────────────────────────────────────────────────────────────────────
# ② Missing fields / illegal JSON / empty output → fallback or explicit stop
# ─────────────────────────────────────────────────────────────────────────────


@pytest.mark.asyncio
async def test_empty_llm_output_collapses_to_fallback_overview_chapter(monkeypatch) -> None:
    """Both attempts empty (reasoning ate the budget) → single Overview chapter."""
    _replay(monkeypatch, ["", ""])

    spine = await SpineSynthesizer().synthesize(
        book_id="bk_3", proposal=_proposal(), exploration=None
    )

    assert len(spine.chapters) == 1
    fallback = spine.chapters[0]
    assert fallback.title == "Linear Algebra – Overview"
    assert fallback.order == 0
    assert fallback.content_type is ContentType.THEORY
    assert len(fallback.learning_objectives) == 2
    assert fallback.summary == "An undergraduate introduction"


@pytest.mark.asyncio
async def test_illegal_json_output_collapses_to_fallback_overview_chapter(monkeypatch) -> None:
    _replay(monkeypatch, ["this is {{ definitely not json", "still { not json"])

    spine = await SpineSynthesizer().synthesize(
        book_id="bk_4", proposal=_proposal(), exploration=None
    )

    assert [c.title for c in spine.chapters] == ["Linear Algebra – Overview"]
    assert spine.chapters[0].order == 0


@pytest.mark.asyncio
async def test_payload_without_chapters_key_still_yields_fallback_spine(monkeypatch) -> None:
    """A payload that keeps the graph but lost ``chapters`` must not crash."""
    _replay(
        monkeypatch,
        [
            json.dumps(
                {"concept_graph": {"nodes": [{"id": "vectors", "label": "Vectors"}], "edges": []}}
            ),
            "",
        ],
    )

    spine = await SpineSynthesizer().synthesize(
        book_id="bk_5", proposal=_proposal(), exploration=None
    )

    assert [c.title for c in spine.chapters] == ["Linear Algebra – Overview"]
    # The surviving concept is re-attached to the fallback chapter.
    assert spine.concept_graph.nodes[0].chapter_id == spine.chapters[0].id


@pytest.mark.asyncio
async def test_critique_with_issues_triggers_revision(monkeypatch) -> None:
    draft = _draft_payload()
    critique = {"issues": ["vectors must precede matrices"], "verdict": "revise"}
    revised = json.loads(json.dumps(draft))
    revised["chapters"][0]["summary"] = "Revised vectors chapter."
    calls = _replay(
        monkeypatch,
        [json.dumps(draft), json.dumps(critique), json.dumps(revised)],
    )
    events: list[str] = []

    async def on_round(name: str, payload: dict[str, Any]) -> None:
        events.append(name)

    agent = SpineSynthesizer()
    _install_prompts(monkeypatch, agent, _critique_prompts())

    spine = await agent.synthesize(
        book_id="bk_6", proposal=_proposal(), exploration=None, on_round=on_round
    )

    assert events == ["draft", "critique_1", "revise_1"]
    assert [c["stage"] for c in calls] == ["spine_draft", "spine_critique", "spine_revise"]
    # The critique prompt carried the serialized draft.
    assert "Vectors" in calls[1]["user_prompt"]
    assert spine.chapters[0].summary == "Revised vectors chapter."
    assert [c.order for c in spine.chapters] == [0, 1]


@pytest.mark.asyncio
async def test_ok_verdict_skips_revision(monkeypatch) -> None:
    draft = _draft_payload()
    calls = _replay(
        monkeypatch,
        [json.dumps(draft), json.dumps({"issues": [], "verdict": "ok"})],
    )
    events: list[str] = []

    async def on_round(name: str, payload: dict[str, Any]) -> None:
        events.append(name)

    agent = SpineSynthesizer()
    _install_prompts(monkeypatch, agent, _critique_prompts())

    spine = await agent.synthesize(
        book_id="bk_7", proposal=_proposal(), exploration=None, on_round=on_round
    )

    assert events == ["draft", "critique_1"]
    assert len(calls) == 2
    # The un-revised draft is what materialised.
    assert spine.chapters[0].summary == "All about vectors."


@pytest.mark.asyncio
async def test_unparseable_critique_is_treated_as_no_issues(monkeypatch) -> None:
    draft = _draft_payload()
    calls = _replay(monkeypatch, [json.dumps(draft), "garbage", "garbage"])
    events: list[str] = []

    async def on_round(name: str, payload: dict[str, Any]) -> None:
        events.append(name)

    agent = SpineSynthesizer()
    _install_prompts(monkeypatch, agent, _critique_prompts())

    spine = await agent.synthesize(
        book_id="bk_8", proposal=_proposal(), exploration=None, on_round=on_round
    )

    # The critique stage retried once and still produced nothing dict-shaped,
    # so the loop stops instead of revising against an imagined critique.
    assert events == ["draft", "critique_1"]
    assert len(calls) == 3
    assert spine.chapters[0].summary == "All about vectors."


@pytest.mark.asyncio
async def test_missing_revise_prompts_keep_the_draft(monkeypatch) -> None:
    draft = _draft_payload()
    critique = {"issues": ["needs work"], "verdict": "revise"}
    calls = _replay(monkeypatch, [json.dumps(draft), json.dumps(critique), "{}"])
    events: list[str] = []

    async def on_round(name: str, payload: dict[str, Any]) -> None:
        events.append(name)

    agent = SpineSynthesizer()
    _install_prompts(
        monkeypatch,
        agent,
        {
            "critique_system": "Critique the draft spine.",
            "critique_user": "Draft:\n{draft_block}",
        },
    )

    spine = await agent.synthesize(
        book_id="bk_9", proposal=_proposal(), exploration=None, on_round=on_round
    )

    assert events == ["draft", "critique_1"]
    assert len(calls) == 2  # revise prompt absent → never called
    assert spine.chapters[0].summary == "All about vectors."


# ─────────────────────────────────────────────────────────────────────────────
# ③ Invariants: count, order, clamping
# ─────────────────────────────────────────────────────────────────────────────


@pytest.mark.asyncio
async def test_chapters_are_reordered_to_follow_concept_dependencies(monkeypatch) -> None:
    """The LLM listed Matrices first, but Matrices depends on Vectors."""
    payload = _draft_payload()
    payload["chapters"] = list(reversed(payload["chapters"]))
    _replay(monkeypatch, [json.dumps(payload)])

    spine = await SpineSynthesizer(max_rounds=1).synthesize(
        book_id="bk_10", proposal=_proposal(), exploration=None
    )

    assert [c.title for c in spine.chapters] == ["Vectors", "Matrices"]
    assert [c.order for c in spine.chapters] == [0, 1]


@pytest.mark.asyncio
async def test_cyclic_concepts_reject_the_plan(monkeypatch) -> None:
    payload = {
        "concept_graph": {
            "nodes": [
                {"id": "a", "label": "A"},
                {"id": "b", "label": "B"},
            ],
            "edges": [
                {"src": "a", "dst": "b", "relation": "depends_on", "rationale": "b builds on a"},
                {"src": "b", "dst": "a", "relation": "depends_on", "rationale": ""},
            ],
        },
        "chapters": [
            {"title": "Alpha", "covers": ["a"]},
            {"title": "Beta", "covers": ["b"]},
        ],
    }
    _replay(monkeypatch, [json.dumps(payload)])

    with pytest.raises(ValueError, match="cycle"):
        await SpineSynthesizer(max_rounds=1).synthesize(
            book_id="bk_11", proposal=_proposal(), exploration=None
        )


@pytest.mark.asyncio
async def test_last_cycle_repair_is_checked_and_names_the_chapters(monkeypatch):
    bad = {"chapters": [{"title": "Alpha", "prerequisites": ["Beta"]},
                        {"title": "Beta", "prerequisites": ["Alpha"]}]}
    good = {"chapters": [{"title": "Alpha"}, {"title": "Beta", "prerequisites": ["Alpha"]}]}
    agent = SpineSynthesizer(max_rounds=1)
    attempts = []

    async def draft(**kwargs):
        return bad

    async def revise(**kwargs):
        attempts.append(kwargs["critique"]["issues"][0])
        return good if len(attempts) == 3 else bad

    monkeypatch.setattr(agent, "_draft", draft)
    monkeypatch.setattr(agent, "_revise", revise)
    spine = await agent.synthesize(book_id="bk_cycle", proposal=_proposal(), exploration=None)
    assert len(attempts) == 3
    assert all("Alpha" in msg and "Beta" in msg for msg in attempts)
    assert spine.chapters[1].prerequisite_ids == [spine.chapters[0].id]


def test_coerce_chapters_skips_unusable_entries() -> None:
    raw: list[Any] = [
        "just a string",
        {"title": ""},
        {"summary": "no title at all"},
        {"title": "Vectors"},
        {"title": "vectors"},  # duplicate, case-insensitive
        42,
        {"title": "Matrices"},
    ]

    with pytest.raises(ValueError, match="alias"):
        SpineSynthesizer._coerce_chapters(raw, ConceptGraph())
    del raw[4]
    chapters = SpineSynthesizer._coerce_chapters(raw, ConceptGraph())

    assert [c.title for c in chapters] == ["Vectors", "Matrices"]


def test_coerce_chapters_clamps_and_normalizes_llm_noise() -> None:
    graph = ConceptGraph(nodes=[ConceptNode(id="vectors", label="Vectors")])
    raw = [
        {
            "title": "T" * 200,
            "learning_objectives": [f"objective {i}" for i in range(10)] + ["", "   "],
            "content_type": "overview",  # reserved for the engine chapter
            "prerequisites": [f"prereq {i}" for i in range(6)] + ["", None],
            "source_anchors": [
                {"kind": "kb", "kb_name": "math", "ref": "d1", "snippet": "s"} for _ in range(8)
            ],
            "covers": ["vectors", "unknown_concept", "", "vectors"],
            "summary": "S" * 500,
        },
        {
            "title": "Quantum",
            "content_type": "quantum",  # not a ContentType value
        },
    ]

    first, second = SpineSynthesizer._coerce_chapters(raw, graph)

    assert first.title == "T" * 160 + "…"
    assert len(first.learning_objectives) == 6
    assert len(first.prerequisites) == 6
    assert len(first.source_anchors) == 6
    assert first.source_anchors[0].kb_name == "math"
    assert first.summary == "S" * 400 + "…"
    assert first.content_type is ContentType.THEORY
    assert (first.__pydantic_extra__ or {}).get("covers") == ["vectors"]
    assert second.content_type is ContentType.THEORY


def test_chapter_taxonomy_proposal_is_preserved_by_the_structured_contract() -> None:
    raw = [{
        "title": "Phương trình bậc hai",
        "learning_objectives": ["Giải phương trình bậc hai một ẩn"],
        "taxonomy": {
            "domain": "Đại số",
            "topic": "Phương trình bậc hai một ẩn",
            "skills": [{"name": "Tính biệt thức", "objectives": ["Tính Δ = b² - 4ac"]}],
        },
    }]
    chapter = SpineSynthesizer._coerce_chapters(raw, ConceptGraph())[0]
    assert chapter.model_dump(mode="json")["taxonomy"] == raw[0]["taxonomy"]


def test_legacy_chapter_without_taxonomy_remains_readable_and_unresolved() -> None:
    legacy = Chapter(title="Hàm số", learning_objectives=["Tính giá trị"])
    payload = legacy.model_dump(mode="json")
    restored = Chapter.model_validate(payload)
    assert "taxonomy" not in payload
    assert restored.title == "Hàm số"
    assert restored.learning_objectives == ["Tính giá trị"]


def test_coerce_graph_drops_unusable_nodes_and_edges() -> None:
    raw: Any = {
        "nodes": [
            {"id": "Vectors!", "label": "Vectors", "weight": 5},  # slug + clamp to 1.0
            {"id": "matrices", "label": "Matrices", "weight": "oops"},  # bad weight → 1.0
            {"label": ""},  # no label → dropped
            "not-a-dict",  # skipped
            {"id": "vectors", "label": "Vectors again"},  # duplicate id → rejected
        ],
        "edges": [
            {"src": "vectors", "dst": "matrices", "relation": "EXTENDS", "rationale": "r"},
            {"src": "vectors", "dst": "vectors"},  # self edge → rejected
            {"src": "vectors", "dst": "ghost"},  # unknown node → rejected
            {
                "src": "vectors",
                "dst": "matrices",
                "relation": "extends",
                "rationale": "r",
            },  # duplicate → dropped
            {"src": "vectors", "dst": "matrices", "relation": "weird"},  # unknown relation → rejected
        ],
    }

    with pytest.raises(ValueError):
        SpineSynthesizer._coerce_graph(raw)
    raw["nodes"].pop()
    with pytest.raises(ValueError, match="Invalid prerequisite"):
        SpineSynthesizer._coerce_graph(raw)
    del raw["edges"][1:3]
    with pytest.raises(ValueError, match="Unknown"):
        SpineSynthesizer._coerce_graph(raw)
    raw["edges"][-1]["relation"] = "REQUIRES_BEFORE"
    graph = SpineSynthesizer._coerce_graph(raw)

    assert [n.id for n in graph.nodes] == ["vectors", "matrices"]
    assert graph.nodes[0].weight == 1.0
    assert graph.nodes[1].weight == 1.0
    assert [(e.src, e.dst, e.relation) for e in graph.edges] == [
        ("vectors", "matrices", "extends"),
        ("vectors", "matrices", "depends_on"),
    ]
    empty = SpineSynthesizer._coerce_graph(None)
    assert empty.nodes == []
    assert empty.edges == []
    also_empty = SpineSynthesizer._coerce_graph(["chapters", "not", "a", "graph"])
    assert also_empty.nodes == []


def test_rejects_hard_cycle() -> None:
    graph = ConceptGraph(
        nodes=[ConceptNode(id=n, label=n.upper()) for n in ("a", "b", "c")],
        edges=[
            ConceptEdge(src="a", dst="b", relation="depends_on", rationale="x"),
            ConceptEdge(src="b", dst="c", relation="depends_on", rationale="long justification"),
            ConceptEdge(src="c", dst="a", relation="depends_on", rationale="yy"),
        ],
    )

    with pytest.raises(ValueError, match="cycle"):
        _remove_cycles(graph)
    assert len(graph.edges) == 3
    # The nodes are untouched.
    assert [n.id for n in graph.nodes] == ["a", "b", "c"]


def test_uncovered_concept_joins_the_most_relevant_chapter() -> None:
    raw = [
        {
            "title": "Vector operations",
            "summary": "dot products and cross products of vectors",
            "covers": ["vectors"],
        },
        {"title": "A short history", "summary": "how algebra evolved over centuries"},
    ]
    graph = ConceptGraph(
        nodes=[
            ConceptNode(id="vectors", label="Vectors"),
            ConceptNode(
                id="euclidean_spaces",
                label="Euclidean spaces",
                description="the geometry of vector spaces",
            ),
        ]
    )
    chapters = SpineSynthesizer._coerce_chapters(raw, graph)

    result = _ensure_full_coverage(chapters, graph)

    vec_ch, hist_ch = chapters
    assert "euclidean_spaces" in (vec_ch.__pydantic_extra__ or {}).get("covers", [])
    assert "euclidean_spaces" not in (hist_ch.__pydantic_extra__ or {}).get("covers", [])
    by_id = {n.id: n for n in result.nodes}
    assert by_id["euclidean_spaces"].chapter_id == vec_ch.id
    assert by_id["vectors"].chapter_id == vec_ch.id


def test_chapter_map_adds_virtual_root_for_disconnected_chapters() -> None:
    chapters = [Chapter(title="Vectors"), Chapter(title="Matrices")]

    cmap = _build_chapter_map(chapters, ConceptGraph(), book_title="Linear Algebra")

    assert cmap.nodes[0].id == "linear_algebra"
    assert cmap.nodes[0].label == "Linear Algebra"
    assert {n.id for n in cmap.nodes} == {"linear_algebra", "vectors", "matrices"}
    assert {(e.src, e.dst, e.relation) for e in cmap.edges} == {
        ("linear_algebra", "vectors", "related"),
        ("linear_algebra", "matrices", "related"),
    }


def test_chapter_map_matches_prerequisite_titles_to_chapter_edges() -> None:
    chapters = [
        Chapter(title="Vectors"),
        Chapter(title="Matrices", prerequisites=["Vectors"]),
    ]

    cmap = _build_chapter_map(chapters, ConceptGraph(), book_title="Linear Algebra")

    # Both chapters are roots of the concept graph (no edges), so the virtual
    # root appears; the explicit prerequisite still produces its own edge.
    assert ("vectors", "matrices", "depends_on") in {(e.src, e.dst, e.relation) for e in cmap.edges}


def test_chapter_map_does_not_lift_shared_concept_into_an_artificial_cycle() -> None:
    chapters = [
        Chapter(id="parallel", title="Mạch song song", covers=["parallel", "equivalent"]),
        Chapter(id="series", title="Mạch nối tiếp", covers=["series", "equivalent"],
                prerequisite_ids=["parallel"]),
    ]
    graph = ConceptGraph(
        nodes=[
            ConceptNode(id="series", label="Series"),
            ConceptNode(id="parallel", label="Parallel"),
            ConceptNode(id="equivalent", label="Equivalent resistance"),
        ],
        edges=[ConceptEdge(src="series", dst="equivalent", relation="depends_on", rationale="series formula")],
    )

    cmap = _build_chapter_map(chapters, graph)

    edges = {(e.src, e.dst, e.relation) for e in cmap.edges}
    assert ("mạch_nối_tiếp", "mạch_song_song", "depends_on") not in edges
    assert ("mạch_song_song", "mạch_nối_tiếp", "depends_on") in edges


def test_render_proposal_and_chunks_shape_the_prompts() -> None:
    text = SpineSynthesizer._render_proposal(_proposal())
    assert "title: Linear Algebra" in text
    assert "estimated_chapters: 2" in text
    assert "rationale: core math for CS students" in text

    assert SpineSynthesizer._render_chunks(None) == "(no exploration evidence)"
    assert SpineSynthesizer._render_chunks(ExplorationReport()) == "(no exploration evidence)"

    report = ExplorationReport(
        chunks=[
            SourceChunk(source="kb", kb_name="math", text="vectors text", score=0.2),
            SourceChunk(source="chat", kb_name="", text="chat text", score=0.9),
            SourceChunk(source="kb", kb_name="math", text="mid text", score=0.5),
        ]
    )
    block = SpineSynthesizer._render_chunks(report)
    assert block.splitlines() == [
        "- [chat] chat text",
        "- [math] mid text",
        "- [math] vectors text",
    ]


def test_clip_and_slug_helpers_are_tolerant_of_garbage() -> None:
    assert _clip(None, 10) == ""
    assert _clip("  hi  ", 10) == "hi"
    assert _clip("ab", 5) == "ab"
    assert _clip("abcdefghij", 5) == "abcde…"

    assert _slug("!!") == "concept"
    assert _slug(None) == "concept"
    assert _slug("Hello, World!") == "hello_world"
    assert _slug("  A  B  ") == "a_b"
    assert len(_slug("x" * 100)) == 48


# ─────────────────────────────────────────────────────────────────────────────
# ④ Prerequisite contract stability, ID churn, and rejected-spine diagnostics
# ─────────────────────────────────────────────────────────────────────────────


async def _async_val(val: Any) -> Any:
    return val


@pytest.mark.asyncio
async def test_prerequisites_resolve_by_title_stable_id_input_id_and_concept_alias(monkeypatch) -> None:
    payload = {
        "concept_graph": {
            "nodes": [
                {"id": "ham_so_bac_hai", "label": "Hàm số y = ax²"},
                {"id": "pt_bac_hai", "label": "Phương trình bậc hai"},
                {"id": "he_thuc_viete", "label": "Hệ thức Vi-ét"},
                {"id": "he_pt", "label": "Hệ phương trình hai ẩn"},
            ],
            "edges": [],
        },
        "chapters": [
            {"id": "ch_legacy0001", "title": "Hàm số y = ax² và đồ thị", "covers": ["ham_so_bac_hai"]},
            {
                "title": "Phương trình bậc hai",
                "covers": ["pt_bac_hai"],
                "prerequisites": ["ch_legacy0001"],  # legacy in-spine input id
            },
            {
                "title": "Hệ thức Vi-ét và biểu thức nghiệm",
                "covers": ["he_thuc_viete"],
                "prerequisites": ["pt_bac_hai"],  # concept alias
            },
            {
                "title": "Hệ phương trình hai ẩn",
                "covers": ["he_pt"],
                "prerequisites": ["Phương trình bậc hai"],  # exact chapter title
            },
        ],
    }
    _replay(monkeypatch, [json.dumps(payload)])
    spine = await SpineSynthesizer(max_rounds=1).synthesize(
        book_id="bk_toan9",
        proposal=BookProposal(title="Toán 9"),
        exploration=None,
    )
    by_title = {c.title: c for c in spine.chapters}
    ids = {c.id for c in spine.chapters}
    for ch in spine.chapters:
        assert set(ch.prerequisite_ids) <= ids
        assert ch.id not in ch.prerequisite_ids
    assert by_title["Phương trình bậc hai"].prerequisite_ids == [by_title["Hàm số y = ax² và đồ thị"].id]
    assert by_title["Hàm số y = ax² và đồ thị"].id != "ch_legacy0001"
    assert by_title["Hệ thức Vi-ét và biểu thức nghiệm"].prerequisite_ids == [by_title["Phương trình bậc hai"].id]
    assert by_title["Hệ phương trình hai ẩn"].prerequisite_ids == [by_title["Phương trình bậc hai"].id]
    ch_map_edges = {(e.src, e.dst, e.relation) for e in spine.concept_graph.edges}
    node_by_ch = {n.chapter_id: n.id for n in spine.concept_graph.nodes if n.chapter_id}
    assert (
        node_by_ch[by_title["Phương trình bậc hai"].id],
        node_by_ch[by_title["Hệ thức Vi-ét và biểu thức nghiệm"].id],
        "depends_on",
    ) in ch_map_edges

    # Current materialized chapter IDs also resolve cleanly when supplied explicitly.
    payload_by_id = {
        "chapters": [
            {"title": "Hàm số y = ax² và đồ thị"},
            {
                "title": "Phương trình bậc hai",
                "prerequisites": [by_title["Hàm số y = ax² và đồ thị"].id],
            },
        ]
    }
    _replay(monkeypatch, [json.dumps(payload_by_id)])
    spine2 = await SpineSynthesizer(max_rounds=1).synthesize(
        book_id="bk_toan9",
        proposal=BookProposal(title="Toán 9"),
        exploration=None,
    )
    assert spine2.chapters[1].prerequisite_ids == [spine2.chapters[0].id]


@pytest.mark.asyncio
async def test_draft_revise_preserves_chapter_ids_so_offered_id_never_churns(monkeypatch) -> None:
    import re as _re

    agent = SpineSynthesizer(max_rounds=1)
    draft = {
        "chapters": [
            {"title": "Hàm số y = ax² và đồ thị"},
            {"title": "Phương trình bậc hai", "prerequisites": ["Hàm số y = ax² và đồ thị"]},
            {"title": "Hệ thức Vi-ét và biểu thức nghiệm", "prerequisites": ["bad_alias_xyz"]},
        ]
    }
    critiques: list[str] = []

    async def fake_draft(**kwargs):
        return draft

    async def fake_revise(**kwargs):
        msg = kwargs["critique"]["issues"][0]
        critiques.append(msg)
        m = _re.search(r"'Phương trình bậc hai'\s*\((ch_[0-9a-f]{10})\)", msg)
        assert m, f"Expected deterministic id in critique: {msg}"
        offered_id = m.group(1)
        return {
            "chapters": [
                {"title": "Hàm số y = ax² và đồ thị"},
                {"title": "Phương trình bậc hai", "prerequisites": ["Hàm số y = ax² và đồ thị"]},
                {"title": "Hệ thức Vi-ét và biểu thức nghiệm", "prerequisites": [offered_id]},
            ]
        }

    monkeypatch.setattr(agent, "_draft", fake_draft)
    monkeypatch.setattr(agent, "_revise", fake_revise)
    spine = await agent.synthesize(book_id="bk_churn", proposal=BookProposal(title="Toán 9"), exploration=None)
    assert len(critiques) == 1
    assert "Use an exact earlier chapter title" in critiques[0]
    by_title = {c.title: c for c in spine.chapters}
    assert by_title["Hệ thức Vi-ét và biểu thức nghiệm"].prerequisite_ids == [
        by_title["Phương trình bậc hai"].id
    ]


@pytest.mark.asyncio
async def test_stale_ch_07f3912964_fails_closed_with_bounded_diagnostic(monkeypatch) -> None:
    bad_payload = {
        "chapters": [
            {"title": "Hàm số y = ax² và đồ thị"},
            {"title": "Phương trình bậc hai"},
            {
                "title": "Hệ thức Vi-ét và biểu thức nghiệm",
                "prerequisites": ["ch_07f3912964"],
            },
            {"title": "Hệ phương trình hai ẩn"},
        ]
    }
    agent = SpineSynthesizer(max_rounds=1)
    rejected: list[dict[str, Any]] = []

    monkeypatch.setattr(agent, "_draft", lambda **k: _async_val(bad_payload))
    monkeypatch.setattr(agent, "_revise", lambda **k: _async_val(bad_payload))
    with pytest.raises(ValueError, match="stale or unknown chapter id"):
        await agent.synthesize(
            book_id="bk_1328151d25",
            proposal=BookProposal(title="Toán 9"),
            exploration=None,
            on_rejected=rejected.append,
        )
    assert len(rejected) == 1
    diag = rejected[0]
    assert diag["schema_version"] == "rejected-spine-diagnostic-v1"
    assert diag["error_code"] == "STALE_CHAPTER_ID"
    assert diag["attempt"] == 3
    assert len(diag["attempt_errors"]) == 4
    assert diag["unresolved_references"] == [
        {
            "chapter_id": diag["chapters"][2]["materialized_id"],
            "chapter_title": "Hệ thức Vi-ét và biểu thức nghiệm",
            "reference": "ch_07f3912964",
            "classification": "stale_or_unknown_chapter_id",
        }
    ]
    assert all(ch["materialized_id"] != "ch_07f3912964" for ch in diag["chapters"])


@pytest.mark.asyncio
async def test_ambiguous_self_and_cyclic_prerequisites_fail_closed(monkeypatch) -> None:
    agent = SpineSynthesizer(max_rounds=1)
    monkeypatch.setattr(agent, "_revise", lambda **k: _async_val({}))
    rejected: list[dict[str, Any]] = []

    ambig = {
        "concept_graph": {"nodes": [{"id": "shared", "label": "Shared Concept"}], "edges": []},
        "chapters": [
            {"title": "Alpha", "covers": ["shared"]},
            {"title": "Beta", "covers": ["shared"]},
            {"title": "Gamma", "prerequisites": ["shared"]},
        ],
    }
    monkeypatch.setattr(agent, "_draft", lambda **k: _async_val(ambig))
    with pytest.raises(ValueError, match="Ambiguous prerequisite"):
        await agent.synthesize(book_id="bk_amb", proposal=_proposal(), exploration=None, on_rejected=rejected.append)
    assert rejected[-1]["error_code"] == "AMBIGUOUS_PREREQUISITE"
    assert rejected[-1]["unresolved_references"][0]["classification"] == "ambiguous"

    self_ref = {"chapters": [{"title": "Alpha", "prerequisites": ["Alpha"]}]}
    monkeypatch.setattr(agent, "_draft", lambda **k: _async_val(self_ref))
    with pytest.raises(ValueError, match="Self-prerequisite forbidden"):
        await agent.synthesize(book_id="bk_self", proposal=_proposal(), exploration=None, on_rejected=rejected.append)
    assert rejected[-1]["error_code"] == "SELF_PREREQUISITE"
    assert rejected[-1]["unresolved_references"][0]["classification"] == "self_reference"

    cyc = {
        "chapters": [
            {"title": "Alpha", "prerequisites": ["Beta"]},
            {"title": "Beta", "prerequisites": ["Alpha"]},
        ]
    }
    monkeypatch.setattr(agent, "_draft", lambda **k: _async_val(cyc))
    with pytest.raises(ValueError, match="Chapter cycle"):
        await agent.synthesize(book_id="bk_cyc", proposal=_proposal(), exploration=None, on_rejected=rejected.append)
    assert rejected[-1]["error_code"] == "CHAPTER_CYCLE"


@pytest.mark.asyncio
async def test_physics_non_math_spine_valid_and_ordered(monkeypatch) -> None:
    payload = {
        "chapters": [
            {"title": "Đại lượng điện U, I, R", "learning_objectives": ["Nêu định nghĩa U, I, R"]},
            {
                "title": "Định luật Ohm",
                "learning_objectives": ["Vận dụng định luật Ohm"],
                "prerequisites": ["Đại lượng điện U, I, R"],
            },
            {
                "title": "Mạch nối tiếp và song song",
                "learning_objectives": ["Tính điện trở tương đương"],
                "prerequisites": ["Định luật Ohm"],
            },
            {
                "title": "Công suất điện",
                "learning_objectives": ["Tính công suất điện và điện năng"],
                "prerequisites": ["Mạch nối tiếp và song song"],
            },
        ]
    }
    _replay(monkeypatch, [json.dumps(payload), json.dumps({"issues": [], "verdict": "ok"})])
    spine = await SpineSynthesizer().synthesize(
        book_id="bk_phys",
        proposal=BookProposal(title="Vật lí 9"),
        exploration=None,
    )
    assert [c.title for c in spine.chapters] == [
        "Đại lượng điện U, I, R",
        "Định luật Ohm",
        "Mạch nối tiếp và song song",
        "Công suất điện",
    ]
    assert spine.chapters[0].prerequisite_ids == []
    assert spine.chapters[1].prerequisite_ids == [spine.chapters[0].id]
    assert spine.chapters[2].prerequisite_ids == [spine.chapters[1].id]
    assert spine.chapters[3].prerequisite_ids == [spine.chapters[2].id]


@pytest.mark.asyncio
async def test_engine_confirm_proposal_rejects_without_persisting_spine_then_persists_valid(tmp_path, monkeypatch) -> None:
    from deeptutor.book.engine import BookEngine
    from deeptutor.book.models import Book, BookStatus
    from deeptutor.book.storage import BookStorage
    from deeptutor.services.path_service import PathService

    ps = PathService(workspace_root=tmp_path / "data")
    storage = BookStorage(path_service=ps)
    engine = BookEngine(storage=storage)
    book = Book(
        id="bk_persist_test",
        title="Toán 9",
        status=BookStatus.DRAFT,
        language="vi",
        proposal=BookProposal(title="Toán 9", description="Test"),
    )
    storage.save_book(book)

    async def _no_explore(self, **kwargs):
        return ExplorationReport(summary="Toán 9")

    monkeypatch.setattr("deeptutor.book.engine.SourceExplorer.explore", _no_explore)

    bad_payload = {
        "chapters": [
            {"title": "Phương trình bậc hai"},
            {"title": "Hệ thức Vi-ét", "prerequisites": ["ch_07f3912964"]},
        ]
    }
    monkeypatch.setattr(SpineSynthesizer, "_draft", lambda self, **k: _async_val(bad_payload))
    monkeypatch.setattr(SpineSynthesizer, "_critique", lambda self, **k: _async_val({"issues": [], "verdict": "ok"}))
    monkeypatch.setattr(SpineSynthesizer, "_revise", lambda self, **k: _async_val(bad_payload))

    with pytest.raises(ValueError, match="stale or unknown chapter id"):
        await engine.confirm_proposal(book_id=book.id)

    assert storage.load_spine(book.id) is None
    assert storage.load_book(book.id).status is BookStatus.DRAFT
    rejected = storage.load_rejected_spine(book.id)
    assert rejected is not None
    assert rejected["error_code"] == "STALE_CHAPTER_ID"
    assert rejected["unresolved_references"][0]["reference"] == "ch_07f3912964"
    log_text = (storage.book_root(book.id) / "log.md").read_text(encoding="utf-8")
    assert "spine_rejected" in log_text

    good_payload = {
        "chapters": [
            {"title": "Phương trình bậc hai"},
            {"title": "Hệ thức Vi-ét", "prerequisites": ["Phương trình bậc hai"]},
        ]
    }
    monkeypatch.setattr(SpineSynthesizer, "_draft", lambda self, **k: _async_val(good_payload))
    saved_book, spine = await engine.confirm_proposal(book_id=book.id)
    assert saved_book.status is BookStatus.SPINE_READY
    loaded = storage.load_spine(book.id)
    assert loaded is not None
    assert len(loaded.chapters) == 2
    assert loaded.chapters[1].prerequisite_ids == [loaded.chapters[0].id]

    pages = await engine.confirm_spine(book_id=book.id, edited_spine=loaded, auto_compile=False)
    assert storage.load_book(book.id).page_count == len(pages)
    assert len(pages) >= 2


@pytest.mark.asyncio
async def test_exact_chapter_title_beats_covered_concept_label_collision(monkeypatch) -> None:
    """Live bk_d300daf79a regression: review chapter covering concept 'Hệ phương trình hai ẩn'
    must not make chapter 3's exact unique title ambiguous."""
    payload = {
        "concept_graph": {
            "nodes": [
                {"id": "ham_so_bac_hai", "label": "Hàm số bậc hai"},
                {"id": "do_thi_parabol", "label": "Đồ thị parabol"},
                {"id": "phuong_trinh_bac_hai", "label": "Phương trình bậc hai"},
                {"id": "he_thuc_viet", "label": "Hệ thức Vi-ét"},
                {"id": "he_phuong_trinh_hai_an", "label": "Hệ phương trình hai ẩn"},
                {"id": "kiem_tra_dap_an", "label": "Kiểm tra đáp án"},
            ],
            "edges": [
                {"src": "ham_so_bac_hai", "dst": "do_thi_parabol", "relation": "depends_on"},
                {"src": "phuong_trinh_bac_hai", "dst": "he_thuc_viet", "relation": "depends_on"},
            ],
        },
        "chapters": [
            {"title": "Hàm số y = ax² và đồ thị", "covers": ["ham_so_bac_hai", "do_thi_parabol"]},
            {"title": "Phương trình bậc hai và cách giải", "covers": ["phuong_trinh_bac_hai", "kiem_tra_dap_an"]},
            {
                "title": "Hệ thức Vi-ét và bài tập phương trình",
                "prerequisites": ["Phương trình bậc hai và cách giải"],
                "covers": ["phuong_trinh_bac_hai", "he_thuc_viet", "kiem_tra_dap_an"],
            },
            {"title": "Hệ phương trình hai ẩn", "covers": ["he_phuong_trinh_hai_an", "kiem_tra_dap_an"]},
            {
                "title": "Kiểm tra tổng hợp các chủ đề",
                "prerequisites": [
                    "Hàm số y = ax² và đồ thị",
                    "Hệ thức Vi-ét và bài tập phương trình",
                    "Hệ phương trình hai ẩn",
                ],
                "covers": [
                    "ham_so_bac_hai",
                    "do_thi_parabol",
                    "phuong_trinh_bac_hai",
                    "he_thuc_viet",
                    "he_phuong_trinh_hai_an",
                    "kiem_tra_dap_an",
                ],
            },
        ],
    }
    _replay(monkeypatch, [json.dumps(payload)])
    spine = await SpineSynthesizer(max_rounds=1).synthesize(
        book_id="bk_d300daf79a",
        proposal=BookProposal(title="Toán 9"),
        exploration=None,
    )
    by_title = {c.title: c for c in spine.chapters}
    ids = {c.id for c in spine.chapters}
    assert set(by_title["Kiểm tra tổng hợp các chủ đề"].prerequisite_ids) == {
        by_title["Hàm số y = ax² và đồ thị"].id,
        by_title["Hệ thức Vi-ét và bài tập phương trình"].id,
        by_title["Hệ phương trình hai ẩn"].id,
    }
    for ch in spine.chapters:
        assert set(ch.prerequisite_ids) <= ids
        assert ch.id not in ch.prerequisite_ids
    assert [c.title for c in spine.chapters][-1] == "Kiểm tra tổng hợp các chủ đề"


@pytest.mark.asyncio
async def test_shared_umbrella_concept_in_covers_does_not_create_false_chapter_cycle(monkeypatch) -> None:
    """Regression for Physics bk_1f9a8e1bd6: a shared skill covered by all chapters
    must not be lifted to the first chapter covering it and manufacture a cycle."""
    payload = {
        "concept_graph": {
            "nodes": [
                {"id": "dai_luong_dien", "label": "Đại lượng điện"},
                {"id": "dinh_luat_ohm", "label": "Định luật Ohm"},
                {"id": "mach_noi_tiep", "label": "Mạch nối tiếp"},
                {"id": "mach_song_song", "label": "Mạch song song"},
                {"id": "dien_tro_tuong_duong", "label": "Điện trở tương đương"},
                {"id": "cong_suat_dien", "label": "Công suất điện"},
                {"id": "dien_nang", "label": "Điện năng"},
                {"id": "don_vi_dien_nang", "label": "Đơn vị điện năng"},
                {"id": "giai_bai_toan_dien", "label": "Giải bài toán điện"},
            ],
            "edges": [
                {"src": "dai_luong_dien", "dst": "dinh_luat_ohm", "relation": "depends_on"},
                {"src": "dai_luong_dien", "dst": "mach_noi_tiep", "relation": "depends_on"},
                {"src": "mach_noi_tiep", "dst": "dien_tro_tuong_duong", "relation": "depends_on"},
                {"src": "mach_song_song", "dst": "dien_tro_tuong_duong", "relation": "depends_on"},
                {"src": "dai_luong_dien", "dst": "cong_suat_dien", "relation": "depends_on"},
                {"src": "cong_suat_dien", "dst": "dien_nang", "relation": "depends_on"},
                {"src": "dien_nang", "dst": "don_vi_dien_nang", "relation": "depends_on"},
                {"src": "dinh_luat_ohm", "dst": "giai_bai_toan_dien", "relation": "depends_on"},
                {"src": "dien_tro_tuong_duong", "dst": "giai_bai_toan_dien", "relation": "depends_on"},
                {"src": "cong_suat_dien", "dst": "giai_bai_toan_dien", "relation": "depends_on"},
                {"src": "don_vi_dien_nang", "dst": "giai_bai_toan_dien", "relation": "depends_on"},
            ],
        },
        "chapters": [
            {
                "title": "Đại lượng điện và định luật Ohm",
                "content_type": "derivation",
                "covers": ["dai_luong_dien", "dinh_luat_ohm", "giai_bai_toan_dien"],
            },
            {
                "title": "Điện trở tương đương trong mạch nối tiếp",
                "content_type": "practice",
                "covers": ["mach_noi_tiep", "dien_tro_tuong_duong", "giai_bai_toan_dien"],
            },
            {
                "title": "Điện trở tương đương trong mạch song song",
                "content_type": "practice",
                "prerequisites": ["Điện trở tương đương trong mạch nối tiếp"],
                "covers": ["mach_song_song", "dien_tro_tuong_duong", "giai_bai_toan_dien"],
            },
            {
                "title": "Công suất điện",
                "content_type": "theory",
                "prerequisites": ["Đại lượng điện và định luật Ohm"],
                "covers": ["cong_suat_dien", "giai_bai_toan_dien"],
            },
            {
                "title": "Điện năng và đổi đơn vị",
                "content_type": "practice",
                "prerequisites": ["Công suất điện"],
                "covers": ["dien_nang", "don_vi_dien_nang", "giai_bai_toan_dien"],
            },
        ],
    }
    _replay(monkeypatch, [json.dumps(payload)])
    spine = await SpineSynthesizer(max_rounds=1).synthesize(
        book_id="bk_phys_shared",
        proposal=BookProposal(title="Vật lí 9"),
        exploration=None,
    )
    assert [c.title for c in spine.chapters] == [ch["title"] for ch in payload["chapters"]]
    by_title = {c.title: c for c in spine.chapters}
    assert by_title["Điện trở tương đương trong mạch nối tiếp"].prerequisite_ids == [
        by_title["Đại lượng điện và định luật Ohm"].id
    ]
    assert by_title["Điện trở tương đương trong mạch song song"].prerequisite_ids == [
        by_title["Điện trở tương đương trong mạch nối tiếp"].id
    ]
    assert by_title["Công suất điện"].prerequisite_ids == [
        by_title["Đại lượng điện và định luật Ohm"].id
    ]
    assert by_title["Điện năng và đổi đơn vị"].prerequisite_ids == [
        by_title["Công suất điện"].id
    ]
    assert spine.prerequisite_audit["valid"] is True

    # Negative control: uniquely owned concept edge contradicting an explicit prerequisite
    # MUST still raise CHAPTER_CYCLE.
    real_cycle = {
        "concept_graph": {
            "nodes": [{"id": "alpha", "label": "Alpha"}, {"id": "beta", "label": "Beta"}],
            "edges": [{"src": "beta", "dst": "alpha", "relation": "depends_on"}],
        },
        "chapters": [
            {"title": "Alpha", "covers": ["alpha"]},
            {"title": "Beta", "prerequisites": ["Alpha"], "covers": ["beta"]},
        ],
    }
    agent = SpineSynthesizer(max_rounds=1)
    monkeypatch.setattr(agent, "_draft", lambda **k: _async_val(real_cycle))
    monkeypatch.setattr(agent, "_revise", lambda **k: _async_val({}))
    with pytest.raises(ValueError, match="Chapter cycle"):
        await agent.synthesize(book_id="bk_real_cycle", proposal=BookProposal(title="Test"), exploration=None)

    # Negative control: genuine reversed physics concept edge MUST still fail closed.
    reversed_phys = {
        "concept_graph": {
            "nodes": [
                {"id": "dinh_luat_ohm", "label": "Định luật Ohm"},
                {"id": "cong_suat_dien", "label": "Công suất điện"},
            ],
            "edges": [{"src": "cong_suat_dien", "dst": "dinh_luat_ohm", "relation": "depends_on"}],
        },
        "chapters": [
            {"title": "Công suất điện", "covers": ["cong_suat_dien"]},
            {"title": "Định luật Ohm", "covers": ["dinh_luat_ohm"]},
        ],
    }
    monkeypatch.setattr(agent, "_draft", lambda **k: _async_val(reversed_phys))
    with pytest.raises(ValueError, match="Semantic prerequisite violation"):
        await agent.synthesize(book_id="bk_rev_phys", proposal=BookProposal(title="Vật lí 9"), exploration=None)
