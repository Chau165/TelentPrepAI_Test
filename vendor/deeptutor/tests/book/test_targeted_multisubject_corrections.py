from __future__ import annotations

import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from deeptutor.book.coverage_plan import (
    _check_subpart_tokens,
    _verify_viete_outputs,
    audit_obligations,
    build_coverage_plan,
)
from deeptutor.book.source_manifest import (
    assign_canonical_owners,
    distinctive_tokens,
    norm_match,
)


def test_math_subpart_does_not_pass_on_a_matching_prose_prefix():
    source = "Giải thích vì sao đồ thị là đường cong trơn đối xứng qua trục tung."
    generated = norm_match("Giải thích vì sao đồ thị là đường cong trơn.")

    ok, _missing = _check_subpart_tokens(source, generated)

    assert ok is False


def test_physics_parallel_formula_token_keeps_both_reciprocals():
    source = "1/Rtđ = 1/R₁ + 1/R₂ (với các điện trở)"

    assert distinctive_tokens(source) == ["1/rtđ=1/r1+1/r2"]


def test_physics_producer_gate_accepts_equivalent_reciprocal_forms_and_rejects_mutations():
    source = "1/Rtđ = 1/R₁ + 1/R₂ (với các điện trở)"
    item = {
        "id": "formula-f70a85ff53fa",
        "kind": "FORMULA",
        "label": "",
        "required": True,
        "quote": source,
    }
    chapter = {
        "id": "ch-parallel",
        "title": "Mạch song song và điện trở tương đương",
        "content_type": "practice",
        "summary": "Công thức điện trở tương đương mạch song song.",
        "learning_objectives": ["Chọn công thức điện trở tương đương mạch song song."],
        "source_item_ids": [item["id"]],
        "page_ids": ["pg-1"],
    }
    manifest = {"document_sha256": "p" * 64, "document_id": "physics.pdf", "items": [item]}
    plan = build_coverage_plan([chapter], [manifest])

    variants = {
        "unicode": source,
        "plain": "1/Rtđ = 1/R1 + 1/R2 (với các điện trở)",
        "tex": r"\frac{1}{R_{\text{tđ}}} = \frac{1}{R_1} + \frac{1}{R_2} (với các điện trở)",
        "grouped_tex": r"\frac{1}{R_{\mathrm{tđ}}}=\frac{1}{R_1}+\frac{1}{R_2}",
        "json_escaped_tex": json.dumps(
            r"\frac{1}{R_{\text{tđ}}}=\frac{1}{R_1}+\frac{1}{R_2}"
        ),
    }
    for body in variants.values():
        page = {
            "id": "pg-1",
            "chapter_id": "ch-parallel",
            "status": "ready",
            "blocks": [{
                "id": "blk-formula",
                "type": "section",
                "status": "ready",
                "params": {"objectives": chapter["learning_objectives"]},
                "payload": {"subsections": [{"heading": "Công thức", "body": body}]},
            }],
        }
        row = next(
            row for row in audit_obligations(plan, [page])["rows"]
            if row["source_item_id"] == item["id"]
        )
        assert row["status"] in {"EXACT", "EQUIVALENT_VERIFIED"}, (body, row)

    for body in (
        r"\frac{1}{R_{\text{tđ}}} = \frac{1}{R_1} (với các điện trở)",
        r"\frac{1}{R_{\text{tđ}}} = \frac{1}{R_1} - \frac{1}{R_2}",
        r"\frac{1}{R_{\text{tđ}}} = \frac{1}{R_1} + \frac{1}{R_3}",
        r"\frac{1}{R_{\text{tđ}}+R_1} = \frac{1}{R_1} + \frac{1}{R_2}",
    ):
        page = {
            "id": "pg-1",
            "chapter_id": "ch-parallel",
            "status": "ready",
            "blocks": [{
                "id": "blk-formula",
                "type": "section",
                "status": "ready",
                "params": {"objectives": chapter["learning_objectives"]},
                "payload": {"subsections": [{"heading": "Công thức", "body": body}]},
            }],
        }
        row = next(
            row for row in audit_obligations(plan, [page])["rows"]
            if row["source_item_id"] == item["id"]
        )
        assert row["status"] not in {"EXACT", "EQUIVALENT_VERIFIED"}, (body, row)


def test_math_viete_solution_split_across_subsections_in_one_block_is_complete():
    obligation = {
        "required_tokens": ["x^2-7x+10=0"],
        "answer_quote": (
            "Bài B: Δ = (-7)² - 4 × 1 × 10 = 9. "
            "Hai nghiệm là x = 2 và x = 5. Tổng bằng 7, tích bằng 10, "
            "(x₁ - x₂)² = 9."
        ),
    }
    bodies = [
        (
            "pg_ba0e0db39e/blk_4dec4fa5d2",
            r"Giải \[x^2-7x+10=0\]. "
            r"\[x_1=\frac{7-3}{2}=2,\ x_2=\frac{7+3}{2}=5\]. "
            r"\[x_1+x_2=2+5=7,\ x_1x_2=2*5=10\].",
        ),
        (
            "pg_ba0e0db39e/blk_4dec4fa5d2",
            r"\[(x_1-x_2)^2=(2-5)^2=9\].",
        ),
    ]

    assert _verify_viete_outputs(obligation, bodies) == "pg_ba0e0db39e/blk_4dec4fa5d2"


def test_math_viete_solution_missing_difference_stays_blocked_across_subsections():
    obligation = {
        "required_tokens": ["x^2-7x+10=0"],
        "answer_quote": (
            "Bài B: Δ = (-7)² - 4 × 1 × 10 = 9. "
            "Hai nghiệm là x = 2 và x = 5. Tổng bằng 7, tích bằng 10, "
            "(x₁ - x₂)² = 9."
        ),
    }
    bodies = [
        (
            "pg_ba0e0db39e/blk_4dec4fa5d2",
            r"Giải \[x^2-7x+10=0\]. "
            r"\[x_1=\frac{7-3}{2}=2,\ x_2=\frac{7+3}{2}=5\]. "
            r"\[x_1+x_2=2+5=7,\ x_1x_2=2*5=10\].",
        ),
        (
            "pg_ba0e0db39e/blk_4dec4fa5d2",
            "Tính tổng và tích hai nghiệm.",
        ),
    ]

    assert _verify_viete_outputs(obligation, bodies) == ""


def test_math_viete_negative_controls_reject_each_missing_or_wrong_output():
    obligation = {
        "required_tokens": ["x^2-7x+10=0"],
        "answer_quote": (
            "Bài B: Δ = (-7)² - 4 × 1 × 10 = 9. "
            "Hai nghiệm là x = 2 và x = 5. Tổng bằng 7, tích bằng 10, "
            "(x₁ - x₂)² = 9."
        ),
    }
    controls = [
        r"\[x^2-7x+10=0\]. \[x_2=5,\ x_1+x_2=2+5=7,\ x_1x_2=2*5=10,\ (x_1-x_2)^2=(2-5)^2=9\].",
        r"\[x^2-7x+10=0\]. \[x_1=2,\ x_1+x_2=2+5=7,\ x_1x_2=2*5=10,\ (x_1-x_2)^2=(2-5)^2=9\].",
        r"\[x^2-7x+10=0\]. \[x_1=3,\ x_2=5,\ x_1+x_2=3+5=7,\ x_1x_2=3*5=15,\ (x_1-x_2)^2=(3-5)^2=4\].",
        r"\[x^2-7x+10=0\]. \[x_1=2,\ x_2=4,\ x_1+x_2=2+4=6,\ x_1x_2=2*4=8,\ (x_1-x_2)^2=(2-4)^2=4\].",
        r"\[x^2-7x+10=0\]. \[x_1=2,\ x_2=5,\ x_1+x_2=2+5=8,\ x_1x_2=2*5=10,\ (x_1-x_2)^2=(2-5)^2=9\].",
        r"\[x^2-7x+10=0\]. \[x_1=2,\ x_2=5,\ x_1+x_2=2+5=7,\ x_1x_2=2*5=12,\ (x_1-x_2)^2=(2-5)^2=9\].",
        r"\[x^2-7x+10=0\]. \[x_1=2,\ x_2=5,\ x_1+x_2=2+5=7,\ x_1x_2=2*5=10,\ (x_1-x_2)^2=(2-5)^2=8\].",
    ]

    for body in controls:
        assert _verify_viete_outputs(obligation, [("pg/block", body)]) == ""


def test_english_sequence_gap_gets_owner_when_adjacent_exercises_share_owner():
    chapters = [
        {
            "id": "ch-reading",
            "title": "Direct reading facts",
            "content_type": "practice",
            "learning_objectives": [
                "Ghi nhận việc Minh trồng cây và Minh về lúc 11:30."
            ],
            "summary": "Ghi nhận dữ kiện trực tiếp.",
        }
    ]
    manifest = {
        "document_sha256": "d" * 64,
        "items": [
            {
                "id": "exercise-e1",
                "kind": "EXERCISE",
                "label": "E1",
                "quote": "Question E1 How many tomato seedlings did Minh and Hoa plant?",
                "required": True,
            },
            {
                "id": "exercise-e2",
                "kind": "EXERCISE",
                "label": "E2",
                "quote": "Question E2 At what time does the garden open on weekends?",
                "required": True,
            },
            {
                "id": "exercise-e3",
                "kind": "EXERCISE",
                "label": "E3",
                "quote": "Question E3 Why did Minh go home at 11:30 a.m.?",
                "required": True,
            },
        ],
    }

    result = assign_canonical_owners(chapters, [manifest])

    assert result["owners"]["exercise-e2"]["primary_owner_chapter_id"] == "ch-reading"
    assert not [c for c in result["conflicts"] if c["item_id"] == "exercise-e2"]


def test_english_sequence_gap_without_two_matching_neighbors_stays_unassigned():
    chapters = [
        {
            "id": "ch-reading",
            "title": "Direct reading facts",
            "content_type": "practice",
            "learning_objectives": ["Ghi nhận số tomato seedlings."],
            "summary": "Ghi nhận dữ kiện trực tiếp.",
        }
    ]
    manifest = {
        "document_sha256": "d" * 64,
        "items": [
            {
                "id": "exercise-e1",
                "kind": "EXERCISE",
                "label": "E1",
                "quote": "Question E1 How many tomato seedlings did Minh and Hoa plant?",
                "required": True,
            },
            {
                "id": "exercise-e3",
                "kind": "EXERCISE",
                "label": "E3",
                "quote": "Question E3 Why did Minh go home at 11:30 a.m.?",
                "required": True,
            },
        ],
    }

    result = assign_canonical_owners(chapters, [manifest])

    assert "exercise-e3" not in result["owners"]
    assert any(c["item_id"] == "exercise-e3" for c in result["conflicts"])
