from __future__ import annotations

import asyncio
import sys
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import AsyncMock, patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from deeptutor.book.blocks.flash_cards import FlashCardsGenerator
from deeptutor.book.blocks.section import SectionGenerator
from deeptutor.book.models import Block, BlockType


def _ctx(block_type: BlockType, payload: dict, allow_bridge_edit: bool):
    params = {"_recovery_hint": "Revise ONLY bridge_text to match the block."}
    if allow_bridge_edit:
        params["_allow_bridge_edit"] = True
        params["_adjacent_outline"] = {"previous": {"type": "callout"}, "next": {"type": "quiz"}}
    block = Block(id="blk_1", type=block_type, params=params, payload=payload)
    chapter = SimpleNamespace(title="Test", summary="", learning_objectives=[])
    page = SimpleNamespace(id="pg_1", blocks=[block])
    return SimpleNamespace(
        block=block,
        chapter=chapter,
        page=page,
        language="vi",
        primary_kb="kb",
        exploration=None,
        recovery_hint=params["_recovery_hint"],
        recovery_original_payload=payload,
    )


def test_flash_cards_repair_preserving_respects_allow_bridge_edit():
    orig = {
        "cards": [{"front": "Q1", "back": "A1", "hint": "H1"}],
        "bridge_text": "Old inaccurate bridge.",
    }
    mock_allow = AsyncMock(
        return_value={
            "cards": [{"front": "Q1", "back": "A1", "hint": "H1"}],
            "bridge_text": "Accurate bridge matching the card content.",
        }
    )
    with patch("deeptutor.book.blocks.flash_cards.llm_json", mock_allow):
        merged, _, _ = asyncio.run(
            FlashCardsGenerator()._repair_preserving(_ctx(BlockType.FLASH_CARDS, orig, True), orig, "fix bridge")
        )
    assert merged["cards"] == orig["cards"]
    assert merged["bridge_text"] == "Accurate bridge matching the card content."
    assert '"bridge_text"' in mock_allow.call_args.kwargs["user_prompt"]

    mock_deny = AsyncMock(
        return_value={
            "cards": [{"front": "Q1", "back": "A1", "hint": "H1"}],
            "bridge_text": "Should not be applied.",
        }
    )
    with patch("deeptutor.book.blocks.flash_cards.llm_json", mock_deny):
        merged2, _, _ = asyncio.run(
            FlashCardsGenerator()._repair_preserving(_ctx(BlockType.FLASH_CARDS, orig, False), orig, "fix card")
        )
    assert merged2["bridge_text"] == "Old inaccurate bridge."
    assert '"bridge_text"' not in mock_deny.call_args.kwargs["user_prompt"]


def test_section_repair_preserving_respects_allow_bridge_edit():
    orig = {
        "intro": "Intro.",
        "subsections": [{"heading": "H1", "role": "core", "focus": "", "body": "Body."}],
        "key_takeaway": "Takeaway.",
        "bridge_text": "Old inaccurate bridge.",
    }
    mock_allow = AsyncMock(
        return_value={
            "intro": "Intro.",
            "subsections": [{"index": 0, "heading": "H1", "body": "Body."}],
            "key_takeaway": "Takeaway.",
            "bridge_text": "Accurate section bridge.",
        }
    )
    with patch("deeptutor.book.blocks.section.llm_json", mock_allow):
        merged, _, _ = asyncio.run(
            SectionGenerator()._repair_preserving(
                ctx=_ctx(BlockType.SECTION, orig, True),
                original_payload=orig,
                recovery_hint="fix bridge",
                rag_context="",
                rag_anchors=[],
                used_rag=False,
                ob_meta={},
            )
        )
    assert merged["subsections"][0]["body"] == "Body."
    assert merged["bridge_text"] == "Accurate section bridge."
    assert '"bridge_text"' in mock_allow.call_args.kwargs["user_prompt"]

    mock_deny = AsyncMock(
        return_value={
            "intro": "Intro.",
            "subsections": [{"index": 0, "heading": "H1", "body": "Body."}],
            "key_takeaway": "Takeaway.",
            "bridge_text": "Should not apply.",
        }
    )
    with patch("deeptutor.book.blocks.section.llm_json", mock_deny):
        merged2, _, _ = asyncio.run(
            SectionGenerator()._repair_preserving(
                ctx=_ctx(BlockType.SECTION, orig, False),
                original_payload=orig,
                recovery_hint="fix body",
                rag_context="",
                rag_anchors=[],
                used_rag=False,
                ob_meta={},
            )
        )
    assert merged2["bridge_text"] == "Old inaccurate bridge."
    assert '"bridge_text"' not in mock_deny.call_args.kwargs["user_prompt"]
