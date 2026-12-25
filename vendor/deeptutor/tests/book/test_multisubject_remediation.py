"""Focused regression tests for multi-subject SourceContentManifest,
text block payload validation, and fail-closed empty-manifest gate behavior.
"""
from __future__ import annotations

import hashlib
import sys
from pathlib import Path
from types import SimpleNamespace

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from deeptutor.book.block_recovery import validate_block_payload
from deeptutor.book.engine import BookEngine
from deeptutor.book.models import Block, BlockStatus, BlockType, Book, BookStatus, Page, PageStatus
from deeptutor.book.source_manifest import build_source_manifest, distinctive_tokens


def _sha(text: str) -> str:
    return hashlib.sha256(text.encode("utf-8")).hexdigest()


def test_text_block_validator_accepts_body_and_rejects_empty():
    ok, errs = validate_block_payload(
        BlockType.TEXT,
        {"format": "markdown", "body": "Nội dung bài học hợp lệ.", "role": "explanation"},
    )
    assert ok is True
    assert errs == []

    bad, bad_errs = validate_block_payload(
        BlockType.TEXT,
        {"format": "markdown", "body": "   ", "role": "explanation"},
    )
    assert bad is False
    assert bad_errs


def test_chemistry_manifest_extracts_we_exercises_answers_and_units():
    page = """Hóa học 9 — Phản ứng và bảo toàn khối lượng
Kiến thức
Mol và khối lượng liên hệ theo m = n × M.
Ví dụ có lời giải
2Mg + O₂ → 2MgO. Với 0,20 mol Mg phản ứng đủ O₂: n(MgO)=0,20 mol; M(MgO)=40 g/mol; m(MgO)=8,0 g.
Bài tập H1
Cân bằng Fe + O₂ → Fe₂O₃. Nêu hệ số nguyên nhỏ nhất.
Bài tập H2
Đốt cháy hoàn toàn 12 g C trong 32 g O₂, thu được duy nhất CO₂. Tính khối lượng CO₂.
Bài tập H3
Cho 0,50 mol CaCO₃ có M = 100 g/mol. Tính khối lượng CaCO₃.
Đáp án chuẩn
H1: 4Fe + 3O₂ → 2Fe₂O₃. H2: 44 g CO₂. H3: 50 g CaCO₃.
Kiểm tra lỗi
Không đổi 0,50 mol thành 50 mol.
Quy tắc: chỉ sinh DRAFT; đối chiếu câu hỏi, đáp án, nguồn trang và kỹ năng trước khi duyệt.
"""
    sm = build_source_manifest([page], document_id="chem.pdf", document_sha256=_sha(page))
    items = sm["items"]
    assert [i["label"] for i in items if i["kind"] == "WORKED_EXAMPLE"] == ["WE"]
    ex = {i["label"]: i for i in items if i["kind"] == "EXERCISE"}
    ans = {i["label"]: i for i in items if i["kind"] == "ANSWER"}
    assert set(ex) == {"H1", "H2", "H3"}
    assert set(ans) == {"H1", "H2", "H3"}
    assert all(ex[k].get("answer_item_id") == ans[k]["id"] for k in ex)
    assert "44g" in distinctive_tokens(ans["H2"]["quote"])
    assert "50g" in distinctive_tokens(ans["H3"]["quote"])
    assert "0,50mol" in distinctive_tokens(ex["H3"]["quote"])
    assert "100g/mol" in distinctive_tokens(ex["H3"]["quote"])


def test_biology_manifest_skips_genetic_ratio_false_formulas():
    page = """Sinh học 9 — Di truyền Mendel cơ bản
Ví dụ có lời giải
Lai Aa × Aa. Đời con có AA : Aa : aa = 1 : 2 : 1; kiểu hình trội : lặn = 3 : 1.
Bài tập S1
Lai Aa × aa. Liệt kê tỉ lệ kiểu gen đời con và xác suất con có kiểu hình lặn.
Bài tập S2
Trong phép lai AA × aa, kiểu gen F1 là gì?
Bài tập S3
Vì sao tỉ lệ 3:1 không có nghĩa chính xác cứ bốn con thì ba con trội?
Đáp án chuẩn
S1: Aa : aa = 1 : 1, xác suất kiểu hình lặn 1/2. S2: 100% Aa. S3: Tỉ lệ là xác suất lý thuyết, kết quả mẫu nhỏ có dao động.
Kiểm tra lỗi
Phân biệt kiểu gen/kiểu hình.
Quy tắc: chỉ sinh DRAFT; đối chiếu câu hỏi, đáp án, nguồn trang và kỹ năng trước khi duyệt.
"""
    sm = build_source_manifest([page], document_id="bio.pdf", document_sha256=_sha(page))
    items = sm["items"]
    assert [i["kind"] for i in items if i["kind"] == "FORMULA"] == []
    assert [i["label"] for i in items if i["kind"] == "EXERCISE"] == ["S1", "S2", "S3"]
    assert [i["label"] for i in items if i["kind"] == "ANSWER"] == ["S1", "S2", "S3"]
    assert all(i.get("answer_item_id") for i in items if i["kind"] == "EXERCISE")


def test_english_literature_history_geography_extract_and_pair():
    eng = """Tiếng Anh 9 — Reading and grammar
Question E1
How many tomato seedlings did Minh and Hoa plant?
Question E4
Choose the correct verb: "Yesterday, Hoa (water / watered) the plants."
Question E5
Rewrite: "They planted six tomato seedlings."
Answer key
E1: Six. E4: watered. E5: Six tomato seedlings were planted by them.
Failure traps
Keep 8:00 a.m. distinct from 11:30 a.m.
"""
    geo = """Địa lí 9 — Bảng số liệu và tính tỉ trọng
Bài tập DL1
Tính tỉ trọng lao động nông nghiệp, công nghiệp, dịch vụ.
Bài tập DL2
Ngành nào nhiều nhất và nhiều hơn bao nhiêu người?
Đáp án chuẩn
DL1: 20%, 30%, 50%. DL2: Dịch vụ, nhiều hơn nông nghiệp 180 người.
Kiểm tra lỗi
Không biến số liệu giả định thành số liệu quốc gia.
Quy tắc: đối chiếu đáp án trước khi duyệt.
"""
    sm_en = build_source_manifest([eng], document_id="en.pdf", document_sha256=_sha(eng))
    assert [i["label"] for i in sm_en["items"] if i["kind"] == "EXERCISE"] == ["E1", "E4", "E5"]
    assert [i["label"] for i in sm_en["items"] if i["kind"] == "ANSWER"] == ["E1", "E4", "E5"]

    sm_geo = build_source_manifest([geo], document_id="geo.pdf", document_sha256=_sha(geo))
    assert [i["label"] for i in sm_geo["items"] if i["kind"] == "EXERCISE"] == ["DL1", "DL2"]
    ans_dl1 = next(i for i in sm_geo["items"] if i["kind"] == "ANSWER" and i["label"] == "DL1")
    ans_dl2 = next(i for i in sm_geo["items"] if i["kind"] == "ANSWER" and i["label"] == "DL2")
    assert {"20%", "30%", "50%"}.issubset(set(ans_dl1["required_tokens"]))
    assert "180người" in ans_dl2["required_tokens"]


def test_engine_blocks_empty_manifest_and_persists_obligations_and_warnings():
    import asyncio

    book = Book(
        id="bk_empty_manifest",
        title="Empty manifest test",
        knowledge_bases=["kb-test"],
        status=BookStatus.COMPILING,
    )
    page = Page(
        id="pg_1",
        book_id=book.id,
        chapter_id="ch_1",
        title="Trang 1",
        status=PageStatus.READY,
        blocks=[
            Block(
                id="blk_1",
                type=BlockType.TEXT,
                status=BlockStatus.READY,
                payload={"format": "markdown", "body": "Nội dung hợp lệ."},
            )
        ],
    )
    saved = []

    class DummyStorage:
        def load_book(self, _bid):
            return book

        def list_pages(self, _bid):
            return [page]

        def load_spine(self, _bid):
            return None

        def load_source_manifest(self, _bid):
            return [{"document_id": "empty.pdf", "document_sha256": _sha("x"), "items": []}]

        def save_book(self, b):
            saved.append(b.metadata.copy())

        def append_log(self, *_args, **_kwargs):
            pass

    engine = BookEngine.__new__(BookEngine)
    engine.storage = DummyStorage()
    engine._run_owners = set()
    asyncio.run(engine._maybe_finalize_book(book.id))

    assert book.metadata["academic_blocked"] is True
    assert book.metadata["academic_gate"] == "ACADEMIC_BLOCKED"
    assert "source_manifest_empty:empty.pdf" in book.metadata["academic_blockers"]
    assert "academic_obligations" in book.metadata
    assert "academic_warnings" in book.metadata
