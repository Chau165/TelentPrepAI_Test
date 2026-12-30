from deeptutor.book.source_manifest import build_source_manifest, resolve_anchor_identity
from deeptutor.book.blocks.base import BlockContext, BlockGenerator
from deeptutor.book.agents.spine_agent import SpineAgent
from deeptutor.book.models import Block, BlockType, Chapter, Page, SourceAnchor
import pytest


def test_unique_exact_quote_recovers_identity_without_verifying_generated_claim():
    m = build_source_manifest(["Ví dụ 1: Treaty\nThe treaty was signed in 1919."], document_id="history.pdf", document_sha256="a" * 64)
    a = resolve_anchor_identity({"kind": "kb", "snippet": "The treaty was signed in 1919."}, [m])
    assert a["document_id"] == "history.pdf"
    assert a["document_sha256"] == "a" * 64
    assert a["pdf_page"] == 1
    assert a["verification_status"] == "UNVERIFIED"
    assert a["span"]["end"] - a["span"]["start"] == len(a["quote"])


def test_fabricated_ambiguous_and_wrong_hash_anchors_stay_unknown():
    text = "Ví dụ 1: Treaty\nThe treaty was signed in 1919."
    m = build_source_manifest([text, text], document_id="history.pdf", document_sha256="a" * 64)
    for a in [{"snippet": "The treaty was signed in 1920."},
              {"snippet": "The treaty was signed in 1919."},
              {"snippet": "The treaty was signed in 1919.", "document_sha256": "b" * 64}]:
        assert resolve_anchor_identity(a, [m]) == a


@pytest.mark.asyncio
async def test_new_block_anchors_are_candidates_and_legacy_anchors_remain_legacy():
    class Generator(BlockGenerator):
        block_type = BlockType.TEXT

        async def _generate(self, ctx):
            return {"body": "A function lesson."}, [
                SourceAnchor(item_id="same-topic", pdf_page=3, snippet="A function source"),
                SourceAnchor(item_id="cross-topic", pdf_page=6, snippet="A systems source", evidence_role="SUPPORT"),
            ], {}

    chapter = Chapter(id="ch", title="Functions")
    block = Block(id="b", type=BlockType.TEXT)
    ctx = BlockContext(book_id="bk", chapter=chapter, page=Page(book_id="bk", chapter_id="ch"), block=block)
    result = await Generator().generate(ctx)
    assert [(a.item_id, a.pdf_page, a.evidence_role) for a in result.source_anchors] == [
        ("same-topic", 3, "CANDIDATE_V1"), ("cross-topic", 6, "CANDIDATE_V1")]
    assert [a["evidence_role"] for a in result.model_dump()["source_anchors"]] == ["CANDIDATE_V1", "CANDIDATE_V1"]
    legacy = SourceAnchor.model_validate({"item_id": "legacy"})
    assert legacy.evidence_role == ""
    assert "evidence_role" not in legacy.model_dump()
    assert "evidence_role" not in Chapter(title="Legacy", source_anchors=[legacy]).model_dump()["source_anchors"][0]


def test_fallback_spine_anchors_are_candidates_not_claim_evidence():
    anchors = SpineAgent._coerce_anchors([{"kind": "kb", "ref": "source.pdf", "snippet": "Source context"}])
    assert len(anchors) == 1
    assert anchors[0].ref == "source.pdf"
    assert anchors[0].evidence_role == "CANDIDATE_V1"
