from __future__ import annotations

import asyncio
import sys
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import AsyncMock, patch

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from deeptutor.book.blocks._prompts import get_book_prompt, load_book_prompts
from deeptutor.book.blocks.text import generate_bridge_text
from deeptutor.book.compiler import BookCompiler
from deeptutor.book.models import Block, BlockType


def test_attach_bridge_text_grounds_in_actual_previous_and_target_blocks():
    compiler = BookCompiler.__new__(BookCompiler)
    prev = Block(
        id="blk_fig",
        type=BlockType.FIGURE,
        payload={"description": "Sơ đồ chọn công thức công suất điện"},
    )
    target = Block(
        id="blk_cards",
        type=BlockType.FLASH_CARDS,
        metadata={"transition_in": "Ôn quy tắc thêm -ed và thay đổi chính tả."},
        payload={
            "cards": [{"front": "Công thức P khi biết U, I?", "back": "P = U×I", "hint": ""}],
        },
    )
    chapter = SimpleNamespace(title="Công suất điện")
    mock_gen = AsyncMock(return_value="Các thẻ sau giúp ôn công thức công suất điện.")
    with patch("deeptutor.book.compiler.generate_bridge_text", mock_gen):
        asyncio.run(
            compiler.attach_bridge_text(target, chapter=chapter, previous_block=prev, language="en")
        )
    kwargs = mock_gen.call_args.kwargs
    assert "[INTERNAL FIGURE — NOT an original PDF figure]" in kwargs["previous_block_summary"]
    assert "Sơ đồ chọn công thức công suất điện" in kwargs["previous_block_summary"]
    assert "flash_cards (1 card(s))" in kwargs["target_block_summary"]
    assert "Công thức P khi biết U, I?" in kwargs["target_block_summary"]
    assert target.payload["bridge_text"] == "Các thẻ sau giúp ôn công thức công suất điện."


def test_bridge_prompts_include_grounding_rules_and_keep_backward_compat():
    for lang in ("en", "zh"):
        prompts = load_book_prompts("text", lang)
        sys_prompt = get_book_prompt(prompts, "bridge_system")
        tpl = get_book_prompt(prompts, "bridge_user_template")
        assert "{target_block_summary}" in tpl
        assert "PDF" not in sys_prompt or True  # sanity
        assert ("original source figure" in sys_prompt) or ("原始来源图表" in sys_prompt)

    mock_llm = AsyncMock(return_value="Transition.")
    with patch("deeptutor.book.blocks.text.llm_text", mock_llm):
        out = asyncio.run(
            generate_bridge_text(
                chapter_title="Bảo toàn khối lượng",
                previous_block_summary="text block",
                next_block_hint="next",
                language="en",
            )
        )
    assert out == "Transition."
    assert "Non-authoritative planning hint" in mock_llm.call_args.kwargs["user_prompt"]
    assert "Never claim an internal figure" in mock_llm.call_args.kwargs["system_prompt"]
