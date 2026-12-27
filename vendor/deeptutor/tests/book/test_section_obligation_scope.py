from types import SimpleNamespace

import pytest

from deeptutor.book.blocks import section
from deeptutor.book.blocks.base import BlockContext
from deeptutor.book.models import Block, BlockType, Chapter, ExplorationReport, Page


@pytest.mark.asyncio
async def test_section_scopes_by_child_contexts_when_parent_context_would_truncate(monkeypatch):
    first = "First obligation " + ("a" * 2500)
    second = "Second obligation " + ("b" * 2500)
    manifest = {"items": [
        {"id": "first", "kind": "EXAMPLE", "label": "1", "quote": first},
        {"id": "second", "kind": "EXAMPLE", "label": "2", "quote": second},
    ]}
    chapter = Chapter(id="chapter", title="Lesson", learning_objectives=["Explain"])
    page = Page(id="page", book_id="book", chapter_id="chapter", title="Lesson")
    block = Block(type=BlockType.SECTION, params={"source_item_ids": ["first", "second"]})
    ctx = BlockContext(book_id="book", chapter=chapter, page=page, block=block,
                       exploration=ExplorationReport(source_manifests=[manifest]))
    seen = {}

    async def fake_rag(**kwargs):
        return SimpleNamespace(text="", anchors=[], used=False)

    async def fake_outline(**kwargs):
        return {"intro": "", "key_takeaway": "", "subsections": [
            {"heading": "First", "source_item_ids": ["first"]},
            {"heading": "Second", "source_item_ids": ["second"]},
        ]}

    async def fake_fill(**kwargs):
        seen[kwargs["sub"]["heading"]] = kwargs["obligation_context"]
        return "Generated subsection."

    monkeypatch.setattr(section, "optional_rag_lookup", fake_rag)
    monkeypatch.setattr(section.SectionGenerator, "_make_outline", lambda self, **kwargs: fake_outline(**kwargs))
    monkeypatch.setattr(section.SectionGenerator, "_fill_subsection", lambda self, **kwargs: fake_fill(**kwargs))
    _, _, metadata = await section.SectionGenerator()._generate(ctx)

    assert metadata["obligation_context"]["truncated"] is True
    assert metadata["obligation_scope"] == "assigned"
    assert first in seen["First"] and second not in seen["First"]
    assert second in seen["Second"] and first not in seen["Second"]


@pytest.mark.asyncio
async def test_outline_preserves_explicit_source_assignment(monkeypatch):
    async def fake_json(**kwargs):
        return {"intro": "", "key_takeaway": "", "subsections": [
            {"heading": "Example", "focus": "One example", "source_item_ids": ["example"]}
        ]}

    monkeypatch.setattr(section, "llm_json", fake_json)
    chapter = Chapter(id="chapter", title="Lesson")
    page = Page(id="page", book_id="book", chapter_id="chapter", title="Lesson")
    ctx = BlockContext(book_id="book", chapter=chapter, page=page, block=Block(type=BlockType.SECTION))
    outline = await section.SectionGenerator()._make_outline(
        ctx=ctx, chapter_title="Lesson", chapter_summary="", objectives=["Explain"],
        focus_topic="Example", section_role="core", target_words=400, rag_context="[id=example] Source."
    )
    assert outline["subsections"][0]["source_item_ids"] == ["example"]


@pytest.mark.asyncio
@pytest.mark.parametrize(
    ("example", "exercise", "answer"),
    [
        ("Ví dụ M(2;2) thuộc parabol.", "Bài A: tính y = 2x².", "y = 8."),
        ("Ví dụ định luật Ohm U = I × R.", "Bài A: I = 2 A, R = 4 Ω.", "U = 8 V."),
    ],
)
@pytest.mark.parametrize("assignment", ["complete", "missing", "duplicate", "foreign"])
async def test_section_scopes_complete_obligations_without_losing_source_or_paired_answer(
    monkeypatch, example, exercise, answer, assignment
):
    manifest = {"items": [
        {"id": "example", "kind": "WORKED_EXAMPLE", "label": "1", "quote": example},
        {"id": "exercise", "kind": "EXERCISE", "label": "A", "quote": exercise},
        {"id": "answer", "kind": "ANSWER", "label": "A", "quote": answer},
    ]}
    chapter = Chapter(id="chapter", title="Bài học", learning_objectives=["Vận dụng kiến thức"])
    page = Page(id="page", book_id="book", chapter_id="chapter", title="Bài học")
    block = Block(type=BlockType.SECTION, params={"source_item_ids": ["example", "exercise"]})
    ctx = BlockContext(book_id="book", chapter=chapter, page=page, block=block,
                       exploration=ExplorationReport(source_manifests=[manifest]))
    seen = {}

    async def fake_rag(**kwargs):
        return SimpleNamespace(text="", anchors=[], used=False)

    async def fake_outline(**kwargs):
        second = {"complete": ["exercise"], "missing": [], "duplicate": ["example"], "foreign": ["unknown"]}[assignment]
        return {"intro": "", "key_takeaway": "", "subsections": [
            {"heading": "Example", "source_item_ids": ["example"]},
            {"heading": "Practice", "source_item_ids": second},
        ]}

    async def fake_fill(**kwargs):
        seen[kwargs["sub"]["heading"]] = kwargs["obligation_context"]
        return "Generated subsection."

    monkeypatch.setattr(section, "optional_rag_lookup", fake_rag)
    monkeypatch.setattr(section.SectionGenerator, "_make_outline", lambda self, **kwargs: fake_outline(**kwargs))
    monkeypatch.setattr(section.SectionGenerator, "_fill_subsection", lambda self, **kwargs: fake_fill(**kwargs))
    _, _, metadata = await section.SectionGenerator()._generate(ctx)

    if assignment == "complete":
        assert example in seen["Example"] and exercise not in seen["Example"]
        assert exercise in seen["Practice"] and answer in seen["Practice"]
        assert example not in seen["Practice"]
        assert metadata["obligation_scope"] == "assigned"
        assert metadata["subsection_source_item_ids"] == [["example"], ["exercise"]]
    else:
        assert all(example in context and exercise in context and answer in context for context in seen.values())
        assert metadata["obligation_scope"] == "unscoped"
        assert metadata["subsection_source_item_ids"] == []
