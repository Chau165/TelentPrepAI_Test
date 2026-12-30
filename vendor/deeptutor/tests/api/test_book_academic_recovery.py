from __future__ import annotations

import asyncio
from uuid import uuid4

from fastapi import FastAPI
from fastapi.testclient import TestClient
import pytest

from deeptutor.api.routers import book as book_router
from deeptutor.book.engine import BookEngine
from deeptutor.book.models import Block, BlockStatus, BlockType, Book, BookStatus, Chapter, Page, PageStatus, Spine
import deeptutor.book.storage as storage_module
from deeptutor.book.blocks import base as blocks_base
from deeptutor.services.path_service import PathService


def _environment(tmp_path, monkeypatch):
    service = PathService(workspace_root=tmp_path / "data")
    monkeypatch.setattr(storage_module, "get_path_service", lambda: service)
    storage_module._storages.clear()
    storage = storage_module.get_book_storage()
    engine = BookEngine(storage=storage)
    active_engine = [engine]
    monkeypatch.setattr(book_router, "get_book_engine", lambda: active_engine[0])
    monkeypatch.setattr(book_router, "resolve_book", lambda book_id: None)
    monkeypatch.setattr(book_router, "log_admin_action", lambda *a, **k: None)
    monkeypatch.setattr(book_router, "log_usage", lambda *a, **k: None)

    storage.save_book(
        Book(id="bk_recovery", status=BookStatus.READY, revision=1, chapter_count=1, page_count=1)
    )
    storage.save_spine(
        Spine(book_id="bk_recovery", chapters=[Chapter(id="ch_1", title="Chapter", page_ids=["pg_1"])])
    )
    storage.save_page(
        Page(
            id="pg_1",
            book_id="bk_recovery",
            chapter_id="ch_1",
            status=PageStatus.READY,
            blocks=[
                Block(
                    id="blk_1",
                    type=BlockType.TEXT,
                    status=BlockStatus.READY,
                    payload={"body": "Original teaching content."},
                )
            ],
        )
    )
    app = FastAPI()
    app.include_router(book_router.router, prefix="/api")
    return TestClient(app), storage, active_engine


def _candidate_engine(engine, monkeypatch):
    proposals = []

    async def propose(*, book_id, page_id, block_id, params_override=None):
        proposals.append((book_id, page_id, block_id))
        page = engine.storage.load_page(book_id, page_id)
        original = page.block_by_id(block_id)
        return original.model_copy(
            update={"payload": {"body": "Original teaching content. Added a verified condition."}}
        )

    monkeypatch.setattr(engine, "propose_block_regeneration", propose, raising=False)
    return proposals


def _propose(client) -> tuple[str, dict]:
    operation_id = str(uuid4())
    response = client.post(
        "/api/books/regenerate-block/propose",
        json={
            "book_id": "bk_recovery",
            "page_id": "pg_1",
            "block_id": "blk_1",
            "params_override": {"_recovery_hint": "add the missing condition"},
            "expected_revision": 1,
            "operation_id": operation_id,
        },
    )
    assert response.status_code == 200
    return operation_id, response.json()


def test_failed_candidate_is_not_persisted_as_proposed_recovery(tmp_path, monkeypatch):
    client, storage, active_engine = _environment(tmp_path, monkeypatch)

    async def fail_propose(*, book_id, page_id, block_id, params_override=None):
        page = storage.load_page(book_id, page_id)
        original = page.block_by_id(block_id)
        return original.model_copy(
            update={
                "status": BlockStatus.ERROR,
                "error": "LLM failed to generate visible subsection content.",
                "payload": {},
            }
        )

    monkeypatch.setattr(active_engine[0], "propose_block_regeneration", fail_propose, raising=False)
    operation_id = str(uuid4())
    response = client.post(
        "/api/books/regenerate-block/propose",
        json={
            "book_id": "bk_recovery",
            "page_id": "pg_1",
            "block_id": "blk_1",
            "params_override": {"_recovery_hint": "add the missing condition"},
            "expected_revision": 1,
            "operation_id": operation_id,
        },
    )

    assert response.status_code == 502
    assert response.json()["detail"]["code"] == "academic_recovery_candidate_generation_failed"
    assert storage.load_academic_recovery_operation("bk_recovery", operation_id) is None


def _commit_body(operation_id: str, proposal: dict) -> dict:
    return {
        "book_id": "bk_recovery",
        "operation_id": operation_id,
        "expected_revision": 1,
        "original_block_hash": proposal["original_block_hash"],
        "candidate_hash": proposal["candidate_hash"],
    }


def test_engine_proposal_runs_generator_on_detached_page(tmp_path, monkeypatch):
    _, storage, active_engine = _environment(tmp_path, monkeypatch)
    engine = active_engine[0]

    class CandidateGenerator:
        async def generate(self, context):
            context.block.payload = {"body": "Candidate teaching content."}
            context.block.status = BlockStatus.READY
            return context.block

    class Registry:
        def get(self, block_type):
            return CandidateGenerator()

    async def attach_bridge_text(*args, **kwargs):
        return None

    monkeypatch.setattr(blocks_base, "get_block_registry", lambda: Registry())
    monkeypatch.setattr(engine.compiler, "attach_bridge_text", attach_bridge_text)

    candidate = asyncio.run(
        engine.propose_block_regeneration(
            book_id="bk_recovery",
            page_id="pg_1",
            block_id="blk_1",
            params_override={"_recovery_hint": "verify candidate"},
        )
    )

    assert candidate is not None
    assert candidate.payload["body"] == "Candidate teaching content."
    assert storage.load_book("bk_recovery").revision == 1
    assert storage.load_page("bk_recovery", "pg_1").block_by_id("blk_1").payload["body"] == "Original teaching content."


def test_proposal_is_non_mutating_and_commit_replays_after_restart(tmp_path, monkeypatch):
    client, storage, active_engine = _environment(tmp_path, monkeypatch)
    proposals = _candidate_engine(active_engine[0], monkeypatch)
    operation_id, proposed = _propose(client)
    replayed_proposal = client.post(
        "/api/books/regenerate-block/propose",
        json={
            "book_id": "bk_recovery",
            "page_id": "pg_1",
            "block_id": "blk_1",
            "params_override": {"_recovery_hint": "add the missing condition"},
            "expected_revision": 1,
            "operation_id": operation_id,
        },
    )
    assert replayed_proposal.status_code == 200
    assert replayed_proposal.json()["candidate_hash"] == proposed["candidate_hash"]
    assert len(proposals) == 1
    assert proposed["operation_id"] == operation_id
    assert proposed["candidate"]["payload"]["body"].endswith("Added a verified condition.")
    assert storage.load_book("bk_recovery").revision == 1
    assert storage.load_page("bk_recovery", "pg_1").block_by_id("blk_1").payload["body"] == "Original teaching content."

    commit_body = _commit_body(operation_id, proposed)
    committed = client.post("/api/books/regenerate-block/commit", json=commit_body)
    assert committed.status_code == 200
    assert committed.json()["status"] == "COMMITTED"
    assert committed.json()["book_revision"] == 2

    # The first response may be lost after the page write. A fresh engine/storage
    # instance represents a service restart; retrying the same operation is a replay.
    storage_module._storages.clear()
    restarted_storage = storage_module.BookStorage(path_service=PathService(workspace_root=tmp_path / "data"))
    active_engine[0] = BookEngine(storage=restarted_storage)
    replayed = client.post("/api/books/regenerate-block/commit", json=commit_body)

    assert replayed.status_code == 200
    assert replayed.json()["book_revision"] == 2
    assert restarted_storage.load_book("bk_recovery").revision == 2
    assert restarted_storage.load_page("bk_recovery", "pg_1").block_by_id("blk_1").payload["body"].endswith(
        "Added a verified condition."
    )


def test_commit_recovers_after_revision_claim_before_page_write(tmp_path, monkeypatch):
    client, storage, active_engine = _environment(tmp_path, monkeypatch)
    _candidate_engine(active_engine[0], monkeypatch)
    operation_id, proposal = _propose(client)
    commit_body = _commit_body(operation_id, proposal)
    save_page = storage.save_page
    failed = [False]

    def interrupt_before_page_write(page):
        if not failed[0]:
            failed[0] = True
            raise OSError("simulated process interruption before page persistence")
        return save_page(page)

    monkeypatch.setattr(storage, "save_page", interrupt_before_page_write)
    with pytest.raises(OSError, match="simulated process interruption"):
        client.post("/api/books/regenerate-block/commit", json=commit_body)
    assert storage.load_book("bk_recovery").revision == 2
    assert storage.load_page("bk_recovery", "pg_1").block_by_id("blk_1").payload["body"] == "Original teaching content."

    resumed = client.post("/api/books/regenerate-block/commit", json=commit_body)
    assert resumed.status_code == 200
    assert resumed.json()["book_revision"] == 2
    assert storage.load_book("bk_recovery").revision == 2
    assert storage.load_page("bk_recovery", "pg_1").block_by_id("blk_1").payload["body"].endswith(
        "Added a verified condition."
    )


def test_commit_recovers_when_response_is_lost_after_page_write(tmp_path, monkeypatch):
    client, storage, active_engine = _environment(tmp_path, monkeypatch)
    _candidate_engine(active_engine[0], monkeypatch)
    operation_id, proposal = _propose(client)
    commit_body = _commit_body(operation_id, proposal)
    save_operation = storage.save_academic_recovery_operation
    failed = [False]

    def interrupt_before_receipt(book_id, operation):
        if operation.get("status") == "COMMITTED" and not failed[0]:
            failed[0] = True
            raise OSError("simulated lost response after page persistence")
        return save_operation(book_id, operation)

    monkeypatch.setattr(storage, "save_academic_recovery_operation", interrupt_before_receipt)
    with pytest.raises(OSError, match="simulated lost response"):
        client.post("/api/books/regenerate-block/commit", json=commit_body)
    assert storage.load_book("bk_recovery").revision == 2
    assert storage.load_page("bk_recovery", "pg_1").block_by_id("blk_1").payload["body"].endswith(
        "Added a verified condition."
    )

    resumed = client.post("/api/books/regenerate-block/commit", json=commit_body)
    assert resumed.status_code == 200
    assert resumed.json()["book_revision"] == 2
    assert storage.load_book("bk_recovery").revision == 2


def test_committed_replay_refuses_a_result_superseded_by_a_later_edit(tmp_path, monkeypatch):
    client, storage, active_engine = _environment(tmp_path, monkeypatch)
    _candidate_engine(active_engine[0], monkeypatch)
    operation_id, proposal = _propose(client)
    commit_body = _commit_body(operation_id, proposal)
    committed = client.post("/api/books/regenerate-block/commit", json=commit_body)
    assert committed.status_code == 200

    changed = client.post(
        "/api/books/update-block",
        json={
            "book_id": "bk_recovery",
            "page_id": "pg_1",
            "block_id": "blk_1",
            "body": "A later authoritative edit.",
            "expected_revision": 2,
        },
    )
    assert changed.status_code == 200
    replayed = client.post("/api/books/regenerate-block/commit", json=commit_body)

    assert replayed.status_code == 409
    assert replayed.json()["detail"]["code"] == "academic_recovery_result_superseded"
    assert storage.load_page("bk_recovery", "pg_1").block_by_id("blk_1").payload["body"] == "A later authoritative edit."


def test_commit_refuses_a_concurrent_revision_without_overwriting_it(tmp_path, monkeypatch):
    client, storage, active_engine = _environment(tmp_path, monkeypatch)
    _candidate_engine(active_engine[0], monkeypatch)
    operation_id, proposal = _propose(client)

    changed = client.post(
        "/api/books/update-block",
        json={"book_id": "bk_recovery", "page_id": "pg_1", "block_id": "blk_1", "body": "Concurrent edit.", "expected_revision": 1},
    )
    assert changed.status_code == 200

    commit = client.post(
        "/api/books/regenerate-block/commit",
        json={
            "book_id": "bk_recovery",
            "operation_id": operation_id,
            "expected_revision": 1,
            "original_block_hash": proposal["original_block_hash"],
            "candidate_hash": proposal["candidate_hash"],
        },
    )

    assert commit.status_code == 409
    assert storage.load_book("bk_recovery").revision == 2
    assert storage.load_page("bk_recovery", "pg_1").block_by_id("blk_1").payload["body"] == "Concurrent edit."
    operation = storage.load_academic_recovery_operation("bk_recovery", operation_id)
    assert operation["status"] == "CONFLICTED"

    resumed_edit = client.post(
        "/api/books/update-block",
        json={
            "book_id": "bk_recovery",
            "page_id": "pg_1",
            "block_id": "blk_1",
            "body": "Concurrent edit, retained after recovery conflict.",
            "expected_revision": 2,
        },
    )
    assert resumed_edit.status_code == 200
    assert storage.load_book("bk_recovery").revision == 3


def test_engine_proposal_passes_exploration_original_payload_and_preserves_bridge_text(tmp_path, monkeypatch):
    _, storage, active_engine = _environment(tmp_path, monkeypatch)
    engine = active_engine[0]
    storage.save_page(
        Page(
            id="pg_1",
            book_id="bk_recovery",
            chapter_id="ch_1",
            status=PageStatus.READY,
            blocks=[
                Block(
                    id="blk_1",
                    type=BlockType.SECTION,
                    status=BlockStatus.READY,
                    payload={
                        "format": "section",
                        "intro": "Intro gốc.",
                        "subsections": [{"heading": "Mục 1", "role": "core", "focus": "f1", "body": "### Mục 1\n\nNội dung gốc.", "target_words": 200}],
                        "key_takeaway": "Tóm tắt gốc.",
                        "bridge_text": "Câu chuyển tiếp gốc.",
                    },
                )
            ],
        )
    )
    storage.save_source_manifest(
        "bk_recovery",
        [{"items": [{"id": "formula-1", "kind": "FORMULA", "quote": "a != 0"}]}],
    )
    captured = {}
    bridge_calls = []

    class CapturingGenerator:
        async def generate(self, context):
            captured["hint"] = context.recovery_hint
            captured["original_payload"] = context.recovery_original_payload
            captured["manifests"] = list(getattr(context.exploration, "source_manifests", []) or [])
            context.block.payload = {
                "format": "section",
                "intro": "Intro gốc.",
                "subsections": [{"heading": "Mục 1", "role": "core", "focus": "f1", "body": "### Mục 1\n\nVới a != 0. Nội dung gốc.", "target_words": 200}],
                "key_takeaway": "Tóm tắt gốc.",
            }
            context.block.status = BlockStatus.READY
            return context.block

    class Registry:
        def get(self, block_type):
            return CapturingGenerator()

    async def attach_bridge_text(*args, **kwargs):
        bridge_calls.append(args)

    monkeypatch.setattr(blocks_base, "get_block_registry", lambda: Registry())
    monkeypatch.setattr(engine.compiler, "attach_bridge_text", attach_bridge_text)

    candidate = asyncio.run(
        engine.propose_block_regeneration(
            book_id="bk_recovery",
            page_id="pg_1",
            block_id="blk_1",
            params_override={"_recovery_hint": "Thêm điều kiện a != 0"},
        )
    )

    assert captured["hint"] == "Thêm điều kiện a != 0"
    assert captured["original_payload"]["subsections"][0]["body"] == "### Mục 1\n\nNội dung gốc."
    assert len(captured["manifests"]) == 1
    assert captured["manifests"][0]["items"][0]["id"] == "formula-1"
    assert candidate.payload["bridge_text"] == "Câu chuyển tiếp gốc."
    assert bridge_calls == []


def test_section_generator_uses_single_localized_preserving_repair(tmp_path, monkeypatch):
    from deeptutor.book.blocks import section as section_module
    from deeptutor.book.models import ExplorationReport

    calls = []

    class FakeRag:
        text = ""
        anchors = []
        used = False

    async def fake_rag(*, query, ctx):
        return FakeRag()

    async def fake_llm_json(*, user_prompt, system_prompt, **kwargs):
        calls.append((system_prompt, user_prompt))
        assert "a != 0" in user_prompt
        assert "Ví dụ 2: M(2;2)" in user_prompt
        assert "formula-1" in user_prompt
        return {
            "intro": "Intro gốc.",
            "subsections": [
                {
                    "index": 0,
                    "heading": "Công thức và hệ số a",
                    "body": "### Công thức và hệ số a\n\nVới a != 0, đồ thị y = ax² là parabol. Ví dụ 2: M(2;2).",
                }
            ],
            "key_takeaway": "Tóm tắt gốc.",
        }

    async def fail_llm_text(**kwargs):
        raise AssertionError("Full subsection regeneration must not run during localized recovery.")

    monkeypatch.setattr(section_module, "optional_rag_lookup", fake_rag)
    monkeypatch.setattr(section_module, "llm_json", fake_llm_json)
    monkeypatch.setattr(section_module, "llm_text", fail_llm_text)

    original = {
        "format": "section",
        "intro": "Intro gốc.",
        "subsections": [
            {
                "heading": "Công thức và hệ số a",
                "role": "core",
                "focus": "focus-1",
                "body": "### Công thức và hệ số a\n\nĐồ thị y = ax² là parabol. Ví dụ 2: M(2;2).",
                "target_words": 250,
            }
        ],
        "key_takeaway": "Tóm tắt gốc.",
        "focus": "Hàm số",
        "role": "intro",
    }
    block = Block(
        id="blk_sec",
        type=BlockType.SECTION,
        status=BlockStatus.READY,
        params={"source_item_ids": ["formula-1"], "_recovery_hint": "Thêm điều kiện a != 0"},
        payload=original,
    )
    page = Page(id="pg_1", book_id="bk_recovery", chapter_id="ch_1", status=PageStatus.READY, blocks=[block])
    ctx = blocks_base.BlockContext(
        book_id="bk_recovery",
        chapter=Chapter(id="ch_1", title="Hàm số", page_ids=["pg_1"]),
        page=page,
        block=block,
        language="vi",
        exploration=ExplorationReport(
            book_id="bk_recovery",
            source_manifests=[{"items": [{"id": "formula-1", "kind": "FORMULA", "quote": "a != 0"}]}],
        ),
        recovery_original_payload=original,
        recovery_hint="Thêm điều kiện a != 0",
    )

    result = asyncio.run(section_module.SectionGenerator().generate(ctx))
    assert result.status == BlockStatus.READY
    assert len(calls) == 1
    assert result.metadata["recovery_mode"] == "localized_preserving"
    assert result.payload["subsections"][0]["role"] == "core"
    assert result.payload["subsections"][0]["focus"] == "focus-1"
    assert result.payload["subsections"][0]["target_words"] == 250
    assert "a != 0" in result.payload["subsections"][0]["body"]
    assert "Ví dụ 2: M(2;2)" in result.payload["subsections"][0]["body"]


def test_section_generator_fails_instead_of_rewriting_on_invalid_localized_repair(monkeypatch):
    from deeptutor.book.blocks import section as section_module

    class FakeRag:
        text = ""
        anchors = []
        used = False

    async def fake_rag(*, query, ctx):
        return FakeRag()

    async def bad_llm_json(**kwargs):
        return {"intro": "Rewritten"}

    async def fail_llm_text(**kwargs):
        raise AssertionError("Must not fall back to destructive full regeneration.")

    monkeypatch.setattr(section_module, "optional_rag_lookup", fake_rag)
    monkeypatch.setattr(section_module, "llm_json", bad_llm_json)
    monkeypatch.setattr(section_module, "llm_text", fail_llm_text)

    original = {
        "format": "section",
        "intro": "Intro gốc.",
        "subsections": [{"heading": "H", "role": "core", "focus": "f", "body": "Body gốc.", "target_words": 200}],
        "key_takeaway": "Tóm tắt gốc.",
    }
    block = Block(id="blk_sec", type=BlockType.SECTION, status=BlockStatus.READY, payload=original)
    page = Page(id="pg_1", book_id="bk_recovery", chapter_id="ch_1", status=PageStatus.READY, blocks=[block])
    ctx = blocks_base.BlockContext(
        book_id="bk_recovery",
        chapter=Chapter(id="ch_1", title="C", page_ids=["pg_1"]),
        page=page,
        block=block,
        language="vi",
        recovery_original_payload=original,
        recovery_hint="Thêm điều kiện a != 0",
    )

    result = asyncio.run(section_module.SectionGenerator().generate(ctx))
    assert result.status == BlockStatus.ERROR
    assert result.payload["subsections"][0]["body"] == "Body gốc."


def test_flash_cards_generator_preserves_existing_cards_during_recovery(monkeypatch):
    from deeptutor.book.blocks import flash_cards as fc_module

    async def fake_llm_json(*, user_prompt, system_prompt, **kwargs):
        assert "a != 0" in user_prompt
        assert "Card 1" in user_prompt
        return {
            "cards": [
                {"front": "Card 1", "back": "Ans 1"},
                {"front": "Đồ thị y = ax²?", "back": "Với a != 0, đồ thị là parabol.", "hint": "h2"},
            ]
        }

    monkeypatch.setattr(fc_module, "llm_json", fake_llm_json)
    original = {
        "cards": [
            {"front": "Card 1", "back": "Ans 1", "hint": "h1"},
            {"front": "Đồ thị y = ax²?", "back": "Đồ thị là parabol.", "hint": "h2"},
        ],
        "bridge_text": "Bridge gốc.",
    }
    block = Block(id="blk_fc", type=BlockType.FLASH_CARDS, status=BlockStatus.READY, payload=original)
    page = Page(id="pg_1", book_id="bk_recovery", chapter_id="ch_1", status=PageStatus.READY, blocks=[block])
    ctx = blocks_base.BlockContext(
        book_id="bk_recovery",
        chapter=Chapter(id="ch_1", title="C", page_ids=["pg_1"]),
        page=page,
        block=block,
        language="vi",
        recovery_original_payload=original,
        recovery_hint="Thêm điều kiện a != 0",
    )

    result = asyncio.run(fc_module.FlashCardsGenerator().generate(ctx))
    assert result.status == BlockStatus.READY
    assert result.payload["bridge_text"] == "Bridge gốc."
    assert result.payload["cards"][0]["hint"] == "h1"
    assert "a != 0" in result.payload["cards"][1]["back"]
    assert result.metadata["recovery_mode"] == "localized_preserving"


def test_quiz_grounding_flags_foreign_script_and_dangling_explanation_artifact():
    from deeptutor.book.quiz_grounding import validate_quiz_block_grounding

    bad_questions = [
        {
            "question_id": "q1",
            "question": "Với y = 0,5x², khi x = 2 thì y = ____.",
            "question_type": "fill_in_blank",
            "options": {},
            "correct_answer": "2",
            "explanation": "Thay x = 2: y = 2. તેથી giá trị là 2.",
        },
        {
            "question_id": "q2",
            "question": "Tính (x1 - x2)² cho 3x² - 10x + 2 = 0.",
            "question_type": "short_answer",
            "options": {},
            "correct_answer": "76/9",
            "explanation": "Áp dụng hệ thức Vi-ét. Kết quả là 76/9. b=f",
        },
    ]
    res_vi = validate_quiz_block_grounding(bad_questions, language="vi")
    assert not res_vi["valid"]
    assert "FOREIGN_SCRIPT_ARTIFACT" in res_vi["question_results"][0]["codes"]
    assert "DANGLING_EXPLANATION_ARTIFACT" in res_vi["question_results"][1]["codes"]

    zh_q = [
        {
            "question_id": "qz",
            "question": "1 + 1 = ?",
            "question_type": "short_answer",
            "options": {},
            "correct_answer": "2",
            "explanation": "根据定义，结果为 2。",
        }
    ]
    assert validate_quiz_block_grounding(zh_q, language="zh")["valid"]


def test_quiz_generator_repair_preserving_removes_stray_token_and_keeps_answers(monkeypatch):
    from deeptutor.book.blocks import _llm_writer, quiz as quiz_module

    async def fake_llm_json(*, user_prompt, system_prompt, **kwargs):
        assert "b=f" in user_prompt
        return {
            "questions": [
                {
                    "index": 0,
                    "question_id": "q-1",
                    "question": "Tổng hai nghiệm?",
                    "question_type": "choice",
                    "options": {"A": "-b/a", "B": "c/a"},
                    "correct_answer": "A",
                    "explanation": "Theo hệ thức Vi-ét.",
                },
                {
                    "index": 1,
                    "question_id": "q-2",
                    "question": "Tính $(x_1-x_2)^2$.",
                    "question_type": "short_answer",
                    "options": {},
                    "correct_answer": "76/9",
                    "explanation": "Kết quả là $\\frac{76}{9}$.",
                },
            ]
        }

    monkeypatch.setattr(_llm_writer, "llm_json", fake_llm_json)
    original = {
        "questions": [
            {
                "question_id": "q-1",
                "question_instance_id": "qi-1",
                "provenance": {"origin": "AI_ADDED"},
                "question": "Tổng hai nghiệm?",
                "question_type": "choice",
                "options": {"A": "-b/a", "B": "c/a"},
                "correct_answer": "A",
                "explanation": "Theo hệ thức Vi-ét.",
            },
            {
                "question_id": "q-2",
                "question_instance_id": "qi-2",
                "provenance": {"origin": "AI_ADDED"},
                "question": "Tính $(x_1-x_2)^2$.",
                "question_type": "short_answer",
                "options": {},
                "correct_answer": "76/9",
                "explanation": "Kết quả là $\\frac{76}{9}$. b=f",
            },
        ],
        "bridge_text": "Bridge quiz.",
    }
    block = Block(id="blk_q", type=BlockType.QUIZ, status=BlockStatus.READY, payload=original)
    page = Page(id="pg_1", book_id="bk_recovery", chapter_id="ch_1", status=PageStatus.READY, blocks=[block])
    ctx = blocks_base.BlockContext(
        book_id="bk_recovery",
        chapter=Chapter(id="ch_1", title="C", page_ids=["pg_1"]),
        page=page,
        block=block,
        language="vi",
        recovery_original_payload=original,
        recovery_hint='Remove ONLY stray token "b=f" from Q[1].explanation.',
    )

    result = asyncio.run(quiz_module.QuizGenerator().generate(ctx))
    assert result.status == BlockStatus.READY
    assert result.payload["bridge_text"] == "Bridge quiz."
    assert result.payload["questions"][0]["provenance"] == {"origin": "AI_ADDED"}
    assert result.payload["questions"][1]["correct_answer"] == "76/9"
    assert "b=f" not in result.payload["questions"][1]["explanation"]
    assert result.metadata["recovery_mode"] == "localized_preserving"


def test_text_and_callout_repair_preserving_allow_updated_bridge_text(tmp_path, monkeypatch):
    from deeptutor.book.blocks import _llm_writer, callout as callout_module, text as text_module

    client, storage, active_engine = _environment(tmp_path, monkeypatch)
    engine = active_engine[0]
    page = storage.load_page("bk_recovery", "pg_1")
    page.blocks[0] = Block(
        id="blk_t",
        type=BlockType.TEXT,
        status=BlockStatus.READY,
        payload={"format": "markdown", "role": "explanation", "body": "Body gốc.", "bridge_text": "Bridge cũ sai."},
    )
    page.blocks.append(
        Block(
            id="blk_c",
            type=BlockType.CALLOUT,
            status=BlockStatus.READY,
            payload={"variant": "common_pitfall", "label": "Watch Out", "body": "Callout gốc.", "bridge_text": "Từ sơ đồ chứng minh được."},
        )
    )
    storage.save_page(page)

    async def fake_llm_json(*, user_prompt, system_prompt, **kwargs):
        if "Callout gốc." in user_prompt:
            return {"body": "Callout gốc.", "bridge_text": "Sơ đồ trước tóm tắt lại các bước đã nêu."}
        return {"body": "Body gốc.", "bridge_text": "Bài A nằm ở phần ôn tập tích hợp."}

    monkeypatch.setattr(_llm_writer, "llm_json", fake_llm_json)
    cand_t = asyncio.run(
        engine.propose_block_regeneration(
            book_id="bk_recovery", page_id="pg_1", block_id="blk_t",
            params_override={"_recovery_hint": "Fix bridge_text only."},
        )
    )
    assert cand_t.status == BlockStatus.READY
    assert cand_t.payload["body"] == "Body gốc."
    assert cand_t.payload["bridge_text"] == "Bài A nằm ở phần ôn tập tích hợp."

    cand_c = asyncio.run(
        engine.propose_block_regeneration(
            book_id="bk_recovery", page_id="pg_1", block_id="blk_c",
            params_override={"_recovery_hint": "Fix bridge_text only."},
        )
    )
    assert cand_c.status == BlockStatus.READY
    assert cand_c.payload["body"] == "Callout gốc."
    assert cand_c.payload["bridge_text"] == "Sơ đồ trước tóm tắt lại các bước đã nêu."
    assert text_module.TextGenerator is not None and callout_module.CalloutGenerator is not None


def test_figure_safe_static_svg_error_rejects_disallowed_markup_and_accepts_parabola_table():
    from deeptutor.book.blocks.figure import _parabola_table, _safe_static_svg_error

    assert "defs" in _safe_static_svg_error('<svg viewBox="0 0 10 10"><defs/></svg>').lower()
    assert "marker" in _safe_static_svg_error('<svg viewBox="0 0 10 10"><path marker-end="url(#a)"/></svg>').lower()
    assert "class" in _safe_static_svg_error('<svg viewBox="0 0 10 10"><text class="t">x</text></svg>').lower()
    assert "entities" in _safe_static_svg_error('<svg viewBox="0 0 10 10"><text>a &gt; 0</text></svg>').lower()
    assert "font-weight" in _safe_static_svg_error('<svg viewBox="0 0 10 10"><text font-weight="bold">x</text></svg>').lower()
    plot = _parabola_table("y = 0,5x² với x = -2, -1, 0, 1, 2")
    assert plot is not None
    assert _safe_static_svg_error(plot) == ""


def test_figure_generator_repair_preserving_returns_safe_svg_and_rejects_defs(monkeypatch):
    from deeptutor.book.blocks import _llm_writer, figure as figure_module

    safe_svg = (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 760 360">'
        '<path d="M440 150 Q550 430 660 150" fill="none" stroke="#0f766e" stroke-width="3"/>'
        '<text x="40" y="58" font-size="14">y = ax², a > 0</text>'
        '</svg>'
    )

    async def fake_ok(*, user_prompt, system_prompt, **kwargs):
        return {"svg": safe_svg}

    monkeypatch.setattr(_llm_writer, "llm_json", fake_ok)
    orig = {
        "render_type": "svg",
        "code": {"language": "svg", "content": '<svg viewBox="0 0 100 100"><defs/><text>a &gt; 0</text></svg>'},
        "description": "Đồ thị parabol",
        "chart_type": "",
        "bridge_text": "Bridge hình gốc.",
    }
    block = Block(id="blk_fig", type=BlockType.FIGURE, status=BlockStatus.READY, payload=orig)
    page = Page(id="pg_1", book_id="bk_recovery", chapter_id="ch_1", status=PageStatus.READY, blocks=[block])
    ctx = blocks_base.BlockContext(
        book_id="bk_recovery", chapter=Chapter(id="ch_1", title="C", page_ids=["pg_1"]),
        page=page, block=block, language="vi",
        recovery_original_payload=orig, recovery_hint="Strip disallowed SVG tags/entities.",
    )
    res = asyncio.run(figure_module.FigureGenerator().generate(ctx))
    assert res.status == BlockStatus.READY
    assert res.payload["code"]["content"] == safe_svg
    assert res.payload["description"] == "Đồ thị parabol"

    async def fake_bad(*, user_prompt, system_prompt, **kwargs):
        return {"svg": '<svg viewBox="0 0 100 100"><defs><marker id="m"/></defs></svg>'}

    monkeypatch.setattr(_llm_writer, "llm_json", fake_bad)
    block2 = Block(id="blk_fig2", type=BlockType.FIGURE, status=BlockStatus.READY, payload=orig)
    ctx2 = blocks_base.BlockContext(
        book_id="bk_recovery", chapter=Chapter(id="ch_1", title="C", page_ids=["pg_1"]),
        page=page, block=block2, language="vi",
        recovery_original_payload=orig, recovery_hint="Strip disallowed SVG tags/entities.",
    )
    res2 = asyncio.run(figure_module.FigureGenerator().generate(ctx2))
    assert res2.status == BlockStatus.ERROR


def test_figure_generator_repair_preserving_rebuilds_symbolic_parabola_deterministically(monkeypatch):
    from deeptutor.book.blocks import _llm_writer, figure as figure_module

    called = False

    async def fail_if_called(**kwargs):
        nonlocal called
        called = True
        raise AssertionError("LLM must not be called for explicit symbolic parabola table repair")

    monkeypatch.setattr(_llm_writer, "llm_json", fail_if_called)
    orig_pos = {
        "render_type": "svg",
        "code": {
            "language": "svg",
            "content": (
                '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 760 360">'
                '<defs><marker id="arrow"/></defs>'
                '<text class="ts" x="40" y="58">y = ax², a &gt; 0</text>'
                '<text x="130" y="106">−2</text><text x="130" y="154">4a</text>'
                '<path d="M440 150 Q495 255 550 290 Q605 255 660 150"/>'
                '<text x="500" y="330">Đỉnh O(0; 0)</text></svg>'
            ),
        },
        "description": "Minh họa bảng giá trị y = ax²",
        "chart_type": "",
        "bridge_text": "Bridge gốc.",
    }
    block = Block(id="blk_parab", type=BlockType.FIGURE, status=BlockStatus.READY, payload=orig_pos)
    page = Page(id="pg_1", book_id="bk_recovery", chapter_id="ch_1", status=PageStatus.READY, blocks=[block])
    ctx = blocks_base.BlockContext(
        book_id="bk_recovery", chapter=Chapter(id="ch_1", title="C", page_ids=["pg_1"]),
        page=page, block=block, language="vi",
        recovery_original_payload=orig_pos, recovery_hint="Repair unsafe static SVG.",
    )
    res = asyncio.run(figure_module.FigureGenerator().generate(ctx))
    assert not called
    assert res.status == BlockStatus.READY
    svg = res.payload["code"]["content"]
    assert figure_module._safe_static_svg_error(svg) == ""
    assert "Q550 430 660 150" in svg
    assert res.payload["description"] == "Minh họa bảng giá trị y = ax²"
    assert res.payload["bridge_text"] == "Bridge gốc."
    # Verify exact Bezier geometry: t=0.25 -> (495, 255), t=0.5 -> (550, 290), t=0.75 -> (605, 255)
    for t, ex, ey in ((0.25, 495, 255), (0.5, 550, 290), (0.75, 605, 255)):
        bx = (1 - t) ** 2 * 440 + 2 * (1 - t) * t * 550 + t ** 2 * 660
        by = (1 - t) ** 2 * 150 + 2 * (1 - t) * t * 430 + t ** 2 * 150
        assert bx == ex and by == ey

    neg_svg = figure_module._symbolic_parabola_table(
        '<svg viewBox="0 0 760 360"><text>y = ax², a &lt; 0</text><text>−2</text><text>4a</text><text>O(0; 0)</text></svg>'
    )
    assert neg_svg is not None and figure_module._safe_static_svg_error(neg_svg) == ""
    assert "Q550 -30 660 250" in neg_svg


def test_figure_generator_initial_generation_enforces_safe_static_svg_rules_and_repairs_class_attr(monkeypatch):
    from deeptutor.agents.visualize import models as viz_models, pipeline as viz_pipeline
    from deeptutor.book.blocks import _llm_writer, figure as figure_module

    seen = {"user_input": "", "generic_repair_called": False, "surgical_repair_called": False}

    class FakePipeline:
        def __init__(self, **kwargs):
            pass

        async def run_analysis(self, *, user_input, history_context, render_mode):
            seen["user_input"] = user_input
            assert render_mode == "figure"
            return viz_models.VisualizationAnalysis(
                render_type="svg", chart_type="diagram", description="Sơ đồ mạch điện cơ bản"
            )

        async def run_code_generation(self, *, user_input, history_context, analysis):
            return '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 100"><rect class="wire" x="10" y="10" width="80" height="40"/></svg>'

        async def run_repair(self, **kwargs):
            seen["generic_repair_called"] = True
            raise AssertionError("Must use surgical static SVG allowlist repair instead of generic run_repair")

    async def fake_llm_json(*, user_prompt, system_prompt, **kwargs):
        seen["surgical_repair_called"] = True
        assert "class/id/marker-end" in system_prompt
        assert "attribute 'class'" in user_prompt
        return {
            "svg": '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 100"><rect x="10" y="10" width="80" height="40" fill="none" stroke="#1f2937" stroke-width="2"/></svg>'
        }

    monkeypatch.setattr(viz_pipeline, "VisualizePipeline", FakePipeline)
    monkeypatch.setattr(_llm_writer, "llm_json", fake_llm_json)
    monkeypatch.setattr(
        "deeptutor.services.llm.config.get_llm_config",
        lambda: type("Cfg", (), {"api_key": "k", "base_url": "http://127.0.0.1:1/v1", "api_version": "", "model": "m", "provider": "openai", "binding": "openai"})(),
    )
    block = Block(id="blk_ohm", type=BlockType.FIGURE, status=BlockStatus.PENDING, payload={}, params={"focus": "Mạch gồm nguồn U, điện trở R và dòng điện I"})
    page = Page(id="pg_ohm", book_id="bk_t4", chapter_id="ch_1", status=PageStatus.PENDING, blocks=[block])
    ctx = blocks_base.BlockContext(
        book_id="bk_t4", chapter=Chapter(id="ch_1", title="Định luật Ohm", page_ids=["pg_ohm"]),
        page=page, block=block, language="vi",
    )
    res = asyncio.run(figure_module.FigureGenerator().generate(ctx))
    assert "NO class/id/marker-end" in seen["user_input"]
    assert not seen["generic_repair_called"]
    assert seen["surgical_repair_called"]
    assert res.status == BlockStatus.READY
    assert figure_module._safe_static_svg_error(res.payload["code"]["content"]) == ""

    # Fail-closed check: if repaired SVG still carries disallowed attribute 'class', generation must fail.
    async def fake_still_bad(**kwargs):
        return {"svg": '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 200 100"><rect class="still-bad" x="10" y="10" width="80" height="40"/></svg>'}

    monkeypatch.setattr(_llm_writer, "llm_json", fake_still_bad)
    res_bad = asyncio.run(figure_module.FigureGenerator().generate(ctx))
    assert res_bad.status == BlockStatus.ERROR
