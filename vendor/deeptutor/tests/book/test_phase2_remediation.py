"""Phase 2 RED -> GREEN regression tests using real v2 regression facts.

Reproduces:
- P0-A: Physics bk_dc49c94e87 missing quiz for Exercise F (12 V x 2 A = 24 W),
        Math bk_b9b7f2d016 WORKED_EXAMPLE-2 partial (M(2;2) vs N(2;3)),
        SectionGenerator missing assigned source items, Physics WORKED_EXAMPLE-2/3/4.
- P0-B: Math bk_b9b7f2d016 underspecified AI-added q-3165dc3a9767 & q-a46d4d24b3df,
        historical bk_1a14567c35 elimination sign error (4x+3y=11; 6x-5y=7),
        option validation & answer-letter bias.
- P0-C: Math bk_b9b7f2d016 pg_fea23dcc1e / blk_37ff64142b empty flash_cards,
        targeted recovery preserving READY block hashes, bounded retries & ledger,
        block schema validators across block types, idempotent resume.
- P1-A: Taxonomy mapping contract (APPROVED vs INFERRED_PENDING_REVIEW vs UNMAPPED vs CONFLICT),
        no fabricated skill IDs, parent domain/topic validation.
- P1-B: Academic gate enforces quiz obligation + grounding + block validity + receipt hash.
"""
from __future__ import annotations

import asyncio
import hashlib
import json
import pathlib
import zipfile
import pytest

from deeptutor.book.models import (
    Block,
    BlockStatus,
    BlockType,
    Chapter,
    ContentType,
    ExplorationReport,
    Page,
    PageStatus,
)

REPO = pathlib.Path(r"p:\TelentPrepAI_Test")
MATH_V2_ZIP = REPO / "artifacts/academic-integrity-review/20261224T1635Z-live-retest-v2/book_bk_b9b7f2d016.zip"
PHYS_V2_ZIP = REPO / "artifacts/academic-integrity-review/20261224T1635Z-live-retest-v2/book_bk_dc49c94e87.zip"


def _load_zip_book(zp: pathlib.Path, root: str):
    with zipfile.ZipFile(zp) as z:
        manifest = json.loads(z.read(f"{root}/manifest.json").decode("utf-8"))
        spine = json.loads(z.read(f"{root}/spine.json").decode("utf-8"))
        sm = json.loads(z.read(f"{root}/source-manifest.json").decode("utf-8"))
        if isinstance(sm, list):
            sm = sm[0]
        pages = [
            json.loads(z.read(n).decode("utf-8"))
            for n in sorted(z.namelist())
            if n.startswith(f"{root}/pages/") and n.endswith(".json")
        ]
        return manifest, spine, sm, pages


# ── P0-A: Coverage-Driven Source-to-Page/Block Planning ─────────────────────


def test_p0a_coverage_plan_enforces_quiz_obligation_for_physics_f():
    """Physics bk_dc49c94e87: Exercise F (U=12V, I=2A -> P=24W) MUST have a quiz obligation."""
    from deeptutor.book.coverage_plan import audit_obligations, build_coverage_plan

    _m, spine, sm, pages = _load_zip_book(PHYS_V2_ZIP, "book_bk_dc49c94e87")
    plan = build_coverage_plan(spine["chapters"], [sm], book_id="bk_dc49c94e87")
    assert plan["version"] == "source-coverage-plan-v1"
    ex_f = [o for o in plan["obligations"] if o.get("label") == "F" and o["kind"] == "EXERCISE" and o["obligation_type"] == "quiz"]
    assert len(ex_f) == 1
    assert ex_f[0]["quiz_required"] is True
    assert ex_f[0]["owner_chapter_id"] == "ch_a207c72de6"
    assert ex_f[0]["answer_quote"] and "24 W" in ex_f[0]["answer_quote"]

    # Even though pg_bd34febce7 prose mentions "P = 24 W", audit MUST fail because quiz is missing!
    audit = audit_obligations(plan, pages)
    f_row = [r for r in audit["rows"] if r["source_item_id"] == ex_f[0]["source_item_id"] and r["obligation_type"] == "quiz"][0]
    assert f_row["status"] == "MISSING"
    assert f_row["reason"] == "QUIZ_OBLIGATION_UNFULFILLED"
    assert audit["blocked"] is True


def test_p0a_coverage_plan_math_worked_example_2_subparts_and_mn_verification():
    """Math bk_b9b7f2d016: WORKED_EXAMPLE-2 requires BOTH M(2;2) and N(2;3) checks."""
    from deeptutor.book.coverage_plan import audit_obligations, build_coverage_plan

    _m, spine, sm, pages = _load_zip_book(MATH_V2_ZIP, "book_bk_b9b7f2d016")
    plan = build_coverage_plan(spine["chapters"], [sm], book_id="bk_b9b7f2d016")
    we2 = [o for o in plan["obligations"] if o["kind"] == "WORKED_EXAMPLE" and o.get("label") == "2"]
    assert len(we2) == 1
    assert we2[0]["quiz_required"] is False
    assert we2[0]["exposition_required"] is True
    subparts_text = " ".join(we2[0]["subparts"])
    assert "M(2;2)" in subparts_text and "N(2;3)" in subparts_text

    audit = audit_obligations(plan, pages)
    we2_row = [r for r in audit["rows"] if r["source_item_id"] == we2[0]["source_item_id"]][0]
    assert we2_row["status"] in ("PARTIAL", "MISSING")
    assert audit["blocked"] is True


def test_p0a_section_architect_guarantees_quiz_block_when_chapter_owns_exercises():
    """PagePlanner must ensure a QUIZ block containing assigned EXERCISE IDs even if LLM omits it."""
    from deeptutor.book.agents.page_planner import SectionArchitect, ensure_obligation_blocks

    ch = Chapter(
        id="ch_pow",
        title="Công suất điện",
        content_type=ContentType.THEORY,
        source_item_ids=["formula-p", "exercise-f"],
    )
    existing_blocks = [
        Block(type=BlockType.SECTION, params={"source_item_ids": ["formula-p", "exercise-f"]}),
        Block(type=BlockType.FLASH_CARDS, params={"source_item_ids": ["formula-p", "exercise-f"]}),
    ]
    manifest = {
        "items": [
            {"id": "formula-p", "kind": "FORMULA", "label": "", "quote": "P = U × I", "required": True},
            {"id": "exercise-f", "kind": "EXERCISE", "label": "F", "quote": "Một điện trở có U = 12 V và I = 2 A. Tính công suất điện.", "required": True},
        ]
    }
    ensured = ensure_obligation_blocks(existing_blocks, ch, [manifest])
    quiz_blocks = [b for b in ensured if b.type == BlockType.QUIZ]
    assert len(quiz_blocks) == 1
    assert "exercise-f" in quiz_blocks[0].params["source_item_ids"]
    assert quiz_blocks[0].params["obligation_kind"] == "source_exercise_quiz"


def test_p0a_section_source_obligation_context_budget_and_truncation_flag():
    """SectionGenerator must format assigned source items with full quotes and report truncation."""
    from deeptutor.book.blocks.section import build_obligation_context

    items = [
        {
            "id": "worked_example-2",
            "kind": "WORKED_EXAMPLE",
            "label": "2",
            "quote": "Ví dụ 2: Điểm M(2;2) thuộc đồ thị y = 0,5x² vì 0,5 × 2² = 2. Điểm N(2;3) không thuộc đồ thị vì 0,5 × 2² != 3.",
            "required_tokens": ["0,5", "m(2;2)", "n(2;3)", "0,5×22=2", "0,5×22!=3"],
        }
    ]
    txt, meta = build_obligation_context(["worked_example-2"], [{"items": items}], max_chars=2000)
    assert "M(2;2)" in txt and "N(2;3)" in txt and "0,5 × 2² != 3" in txt
    assert meta["truncated"] is False
    assert meta["included_ids"] == ["worked_example-2"]

    txt_small, meta_small = build_obligation_context(["worked_example-2"], [{"items": items}], max_chars=40)
    assert meta_small["truncated"] is True
    assert "worked_example-2" in meta_small["omitted_ids"]


# ── P0-B: Source-Grounded Self-Contained Quiz Validation ────────────────────


def test_p0b_catches_real_v2_underspecified_ai_ticket_questions():
    """Math bk_b9b7f2d016: q-3165dc3a9767 and q-a46d4d24b3df MUST be rejected as underspecified."""
    from deeptutor.book.quiz_grounding import validate_quiz_question_grounding

    _m, _s, _sm, pages = _load_zip_book(MATH_V2_ZIP, "book_bk_b9b7f2d016")
    qs = {}
    for p in pages:
        for b in p.get("blocks") or []:
            if b.get("type") == "quiz":
                for q in b["payload"].get("questions") or []:
                    qs[q["question_id"]] = q

    assert "q-3165dc3a9767" in qs and "q-a46d4d24b3df" in qs
    r1 = validate_quiz_question_grounding(qs["q-3165dc3a9767"])
    assert r1["valid"] is False
    assert any(c in r1["codes"] for c in ("MISSING_GIVENS", "GENERIC_PLACEHOLDER_ANSWER", "UNATTACHED_REFERENCE")), r1

    r2 = validate_quiz_question_grounding(qs["q-a46d4d24b3df"])
    assert r2["valid"] is False
    assert any(c in r2["codes"] for c in ("MISSING_GIVENS", "UNATTACHED_REFERENCE", "SELF_REPORTED_UNSOLVABLE")), r2

    # Source-preserving Bài C MUST pass grounding!
    q_c = [q for q in qs.values() if "exercise-12a659626545" in (q.get("source_item_ids") or [])][0]
    rc = validate_quiz_question_grounding(q_c)
    assert rc["valid"] is True, rc


def test_p0b_catches_historical_elimination_sign_error():
    """Math v1 bk_1a14567c35 q_6: adding positive multiples of 4x+3y=11 and 6x-5y=7 cannot eliminate x."""
    from deeptutor.book.quiz_grounding import validate_quiz_question_grounding

    bad_q = {
        "question_id": "q-bad-elim",
        "question_type": "choice",
        "question": "Cho hệ phương trình 4x + 3y = 11 và 6x - 5y = 7. Muốn khử x bằng cách cộng hai phương trình sau khi nhân với các số nguyên dương, nên nhân phương trình thứ nhất và thứ hai lần lượt với số nào?",
        "options": {"A": "3 và 2", "B": "2 và 3", "C": "5 và 3", "D": "3 và 5"},
        "correct_answer": "A",
        "explanation": "Nhân với 3 và 2 rồi cộng.",
    }
    res = validate_quiz_question_grounding(bad_q)
    assert res["valid"] is False
    assert "ELIMINATION_SIGN_ERROR" in res["codes"]

    # Valid elimination: 2x+3y=7 and 5x-2y=4 eliminate y by adding positive multiples (2 and 3)
    good_q = {
        "question_id": "q-good-elim",
        "question_type": "choice",
        "question": "Cho hệ phương trình 2x + 3y = 7 và 5x - 2y = 4. Muốn khử y bằng cách cộng hai phương trình sau khi nhân với các số nguyên dương, nên nhân lần lượt với số nào?",
        "options": {"A": "2 và 3", "B": "3 và 2", "C": "5 và 2", "D": "2 và 5"},
        "correct_answer": "A",
        "explanation": "Nhân 1 với 2 được 6y, nhân 2 với 3 được -6y; cộng lại triệt tiêu y.",
    }
    assert validate_quiz_question_grounding(good_q)["valid"] is True


def test_p0b_detects_option_invalid_keys_duplicates_and_answer_bias():
    """Choice validators must reject invalid key, duplicate options, and warn on all-A distribution."""
    from deeptutor.book.quiz_grounding import validate_quiz_block_grounding

    bad_opts = {
        "question_id": "q-dup",
        "question_type": "choice",
        "question": "2 + 2 bằng bao nhiêu?",
        "options": {"A": "4", "B": "4", "C": "5"},
        "correct_answer": "Z",
    }
    res = validate_quiz_block_grounding([bad_opts])
    assert res["valid"] is False
    assert "INVALID_OPTION_KEY" in res["question_results"][0]["codes"]
    assert "DUPLICATE_OPTION_TEXT" in res["question_results"][0]["codes"]

    biased = [
        {"question_id": f"q-{i}", "question_type": "choice", "question": f"Tính {i}+1?", "options": {"A": str(i+1), "B": str(i+2), "C": str(i+3)}, "correct_answer": "A"}
        for i in range(4)
    ]
    res_bias = validate_quiz_block_grounding(biased)
    assert "ANSWER_LETTER_BIAS" in res_bias["warnings"]


# ── P0-C: Targeted Partial-Block Recovery & Block Validation ────────────────


def test_p0c_validates_all_block_types_and_reproduces_empty_flashcards():
    """Math v2 blk_37ff64142b empty flash_cards must fail payload validation strictly."""
    from deeptutor.book.block_recovery import validate_block_payload

    ok, errs = validate_block_payload(BlockType.FLASH_CARDS, {"cards": []})
    assert ok is False and errs

    ok, errs = validate_block_payload(BlockType.FLASH_CARDS, {"cards": [{"front": "Q", "back": ""}]})
    assert ok is False and errs

    ok, errs = validate_block_payload(BlockType.FLASH_CARDS, {"cards": [{"front": "Q1", "back": "A1"}]})
    assert ok is True

    ok, errs = validate_block_payload(BlockType.SECTION, {"intro": "Hi", "subsections": [{"heading": "H", "body": ""}]})
    assert ok is False and errs

    ok, errs = validate_block_payload(BlockType.QUIZ, {"questions": []})
    assert ok is False and errs

    ok, errs = validate_block_payload(BlockType.CONCEPT_GRAPH, {"nodes": [{"id": "n1"}], "edges": [{"src": "n1", "dst": "missing"}]})
    assert ok is False and errs


def test_p0c_targeted_recovery_preserves_ready_blocks_and_logs_attempts(tmp_path):
    """Recovery must only retry errored blocks, preserve READY content hashes, cap retries, and write ledger."""
    from deeptutor.book.block_recovery import RecoveryLedger, block_content_hash, recover_page_blocks

    ready_blk = Block(
        id="blk_ok",
        type=BlockType.QUIZ,
        status=BlockStatus.READY,
        payload={"questions": [{"question_id": "q-1", "question": "Cho y=2x^2, tính y(2)?", "correct_answer": "8", "question_type": "written"}]},
    )
    bad_blk = Block(
        id="blk_37ff64142b",
        type=BlockType.FLASH_CARDS,
        status=BlockStatus.ERROR,
        error="LLM did not return any flashcards.",
        payload={},
    )
    page = Page(id="pg_fea23dcc1e", chapter_id="ch_1", title="Hàm số", status=PageStatus.PARTIAL, blocks=[ready_blk, bad_blk])
    ready_hash_before = block_content_hash(ready_blk)

    calls = []

    async def flaky_runner(blk: Block, attempt: int, hint: str):
        calls.append((blk.id, attempt, hint))
        if attempt == 0:
            blk.status = BlockStatus.ERROR
            blk.error = "LLM did not return any flashcards."
            blk.payload = {}
        else:
            blk.status = BlockStatus.READY
            blk.error = ""
            blk.payload = {"cards": [{"front": "Đồ thị y=ax²?", "back": "Parabol đỉnh O(0;0)", "hint": ""}]}

    ledger = RecoveryLedger(tmp_path / "recovery-attempts.jsonl")
    result = asyncio.run(
        recover_page_blocks(page, flaky_runner, ledger=ledger, book_id="bk_test", max_attempts=2, model_version="test-model")
    )
    assert block_content_hash(ready_blk) == ready_hash_before
    assert all(cid == "blk_37ff64142b" for cid, _a, _h in calls)
    assert len(calls) == 2
    assert bad_blk.status == BlockStatus.READY
    assert result["recovered"] == ["blk_37ff64142b"]
    assert result["exhausted"] == []
    entries = ledger.read_all()
    assert len(entries) == 2
    assert entries[-1]["outcome"] == "RECOVERED"
    assert entries[-1]["prompt_hash"] and len(entries[-1]["prompt_hash"]) == 64

    # Idempotent second run must not call runner again
    calls.clear()
    result2 = asyncio.run(
        recover_page_blocks(page, flaky_runner, ledger=ledger, book_id="bk_test", max_attempts=2)
    )
    assert calls == []
    assert result2["recovered"] == []


def test_p0c_recovery_exhaustion_stays_blocked_without_empty_fallback(tmp_path):
    """When retries are exhausted, block stays ERROR and page stays PARTIAL (never empty READY)."""
    from deeptutor.book.block_recovery import RecoveryLedger, recover_page_blocks

    ready_blk = Block(id="blk_ok", type=BlockType.TEXT, status=BlockStatus.READY, payload={"markdown": "Nội dung hợp lệ"})
    bad_blk = Block(id="blk_fc", type=BlockType.FLASH_CARDS, status=BlockStatus.ERROR, error="empty", payload={})
    page = Page(id="pg_1", chapter_id="ch_1", title="T", status=PageStatus.PARTIAL, blocks=[ready_blk, bad_blk])

    async def always_empty(blk: Block, attempt: int, hint: str):
        blk.status = BlockStatus.READY  # Simulate buggy generator returning empty cards
        blk.payload = {"cards": []}

    ledger = RecoveryLedger(tmp_path / "rec.jsonl")
    res = asyncio.run(recover_page_blocks(page, always_empty, ledger=ledger, book_id="bk_x", max_attempts=2))
    assert bad_blk.status == BlockStatus.ERROR
    assert page.status == PageStatus.PARTIAL
    assert res["exhausted"] == ["blk_fc"]
    assert ledger.read_all()[-1]["outcome"] == "EXHAUSTED"


# ── P1-A: Domain/Skill Taxonomy Mapping ─────────────────────────────────────


def test_p1a_taxonomy_mapping_never_fabricates_skill_ids_and_tracks_provenance():
    """No fake IDs when catalog unconfigured; distinguishes APPROVED, INFERRED_PENDING_REVIEW, UNMAPPED, CONFLICT."""
    from deeptutor.book.taxonomy import build_taxonomy_mappings

    items = [
        {"id": "ex-1", "kind": "EXERCISE", "label": "A", "quote": "Điện trở R = 15 Ω, U = 30 V. Tính I theo định luật Ohm."},
        {"id": "ex-2", "kind": "EXERCISE", "label": "X", "quote": "Bài toán chưa có kỹ năng tương ứng trong danh mục."},
    ]
    chapters = [{"id": "ch_ohm", "title": "Định luật Ohm", "source_item_ids": ["ex-1", "ex-2"]}]

    # Unconfigured catalog -> UNMAPPED, zero invented IDs
    unmapped = build_taxonomy_mappings(items, chapters, catalog=None)
    assert all(m["provenance"] == "UNMAPPED" for m in unmapped["mappings"])
    assert all(m["approved_skill_ids"] == [] for m in unmapped["mappings"])

    # Real catalog matching Academic Manager schema
    catalog = {
        "taxonomy_version": "tax-2026-v1",
        "domains": [{"id": "dom-1", "subject_id": "sub-phys", "code": "ELEC", "name": "Điện học"}],
        "topics": [{"id": "top-1", "domain_id": "dom-1", "code": "OHM", "name": "Định luật Ohm"}],
        "skills": [
            {"id": "sk-ohm-1", "topic_id": "top-1", "code": "OHM_CALC", "name": "Định luật Ohm", "learning_objective": "Tính U, I, R theo định luật Ohm", "is_active": True}
        ],
    }
    res = build_taxonomy_mappings(items, chapters, catalog=catalog, approved_overrides={"ex-1": ["sk-ohm-1"]})
    by_id = {m["source_item_id"]: m for m in res["mappings"]}
    assert by_id["ex-1"]["provenance"] == "APPROVED"
    assert by_id["ex-1"]["approved_skill_ids"] == ["sk-ohm-1"]
    assert by_id["ex-1"]["domain_id"] == "dom-1"
    assert by_id["ex-2"]["provenance"] == "UNMAPPED"

    # Duplicate skill name -> CONFLICT
    dup_catalog = {
        **catalog,
        "skills": catalog["skills"] + [
            {"id": "sk-ohm-2", "topic_id": "top-1", "code": "OHM_DUP", "name": "Định luật Ohm", "learning_objective": "Trùng tên định luật Ohm", "is_active": True}
        ],
    }
    res_dup = build_taxonomy_mappings(items[:1], chapters, catalog=dup_catalog)
    assert res_dup["mappings"][0]["provenance"] == "CONFLICT"
    assert res_dup["mappings"][0]["approved_skill_ids"] == []
