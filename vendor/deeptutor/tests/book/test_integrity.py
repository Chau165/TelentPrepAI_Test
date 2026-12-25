import json
from pathlib import Path
import pytest
from deeptutor.book import integrity as quiz
from deeptutor.book.agents.spine_synthesizer import Chapter, ConceptGraph, _topological_sort

questions = json.loads(Path(__file__).with_name("pg_5a6fc801e7.json").read_text(encoding="utf8"))

@pytest.mark.parametrize("index,expected", [(0,"INVALID"),(1,"NEEDS_REVIEW"),(2,"INVALID")])
def test_export(index, expected):
    assert quiz.validate_question(questions[index]) == expected

@pytest.mark.parametrize("changes", [
    {"correct_answer":"Z"}, {"correct_answer":"B"}, {"explanation":"Đáp án B"},
    {"options":{"A":"x=0","B":"x=1"}}, {"question_type":"unknown"},
    {"options":{"A":"x=0"," A ":"x=1"}}, {"explanation":"N/A"},
])
def test_bad_choice(changes):
    assert quiz.validate_question(dict(questions[0], **changes)) == "INVALID"

def test_valid_choice_and_prose():
    q = dict(questions[0], options={"A":"x^2=1","B":"x=1"}, explanation="Đáp án A. N/A ở cột phụ.")
    assert quiz.validate_question(q) == "NEEDS_REVIEW"
    assert quiz.validate_question(dict(q, correct_answer="B")) == "INVALID"
    assert quiz.validate_question(dict(q, explanation="Đáp án B")) == "INVALID"

def test_system():
    q = dict(questions[0], question="Giải hệ x+2y=14; 2x+y=16", options={"A":"(6,4)","B":"(5,4)"}, explanation="Thay vào cả hai phương trình.")
    assert quiz.validate_question(q) == "NEEDS_REVIEW"
    assert quiz.validate_question(dict(q,correct_answer="B")) == "INVALID"

def test_explicit_order():
    a,b = Chapter(title="Ohm"), Chapter(title="Power",prerequisites=["Ohm"])
    assert _topological_sort([b,a],ConceptGraph()) == [a,b]
    with pytest.raises(ValueError):
        _topological_sort([a,Chapter(title="Ohm"),b],ConceptGraph())

def test_actual_wrong_key():
    q = json.loads(Path(__file__).with_name("pg_e8131c7c61.json").read_text(encoding="utf8"))
    assert quiz.validate_question(q) == "INVALID"
    assert quiz.validate_question(dict(q, correct_answer="C", explanation="6+8=14, 12+4=16")) == "NEEDS_REVIEW"

def test_evidence_scope():
    verify = quiz.verify_quote
    pages = ["Định luật Ohm", "Vi-ét: tổng hai nghiệm"]
    digest = "a"*64
    anchor = dict(source_document_sha256=digest, pdf_page=2, quote=pages[1], block_id="b",
                  chunk_id="c",kb_name="k", document_id="d")
    assert verify(anchor, pages[1], "b", digest, pages, {"c":pages[1]}, "k","d")
    for changes in [dict(pdf_page=1),dict(quote="Vi-et"),dict(block_id="x"),dict(source_document_sha256="b"*64),dict(chunk_id="z")]:
        assert not verify(dict(anchor, **changes), pages[1], "b", digest,pages,{"c":pages[1]},"k","d")
    assert not verify(anchor, pages[1]+" = 17", "b",digest,pages,{"c":pages[1]},"k","d")

@pytest.mark.parametrize("stem,correct,wrong", [
    ("Tính biệt thức của phương trình 2x^2-3x+1=0", "1", "9"),
    (r"Tính cường độ dòng điện khi R=15\,\Omega và U=30\,\text{V}", "2 A", "2 V"),
    (r"Điện trở tương đương của R_1=12\,\Omega và R_2=6\,\Omega song song", "4 Ω", "18 Ω"),
    ("Tính điện năng của thiết bị 100 W trong 3 giờ theo kWh", "0,3 kWh", "300 kWh"),
])
def test_calculation(stem, correct, wrong):
    q = dict(questions[1], question=stem, correct_answer=correct, explanation="Kết quả = "+correct)
    assert quiz.validate_question(q) == "NEEDS_REVIEW"
    assert quiz.validate_question(dict(q, correct_answer=wrong)) == "INVALID"
    assert quiz.validate_question(dict(q, explanation="Kết quả = "+wrong)) == "INVALID"


def test_incomplete_and_duplicate():
    assert quiz.quiz_status([questions[1]],2) == "INVALID"
    assert quiz.quiz_status([questions[1]]*2,2) == "INVALID"
    assert quiz.quiz_status([questions[1]],1) == "NEEDS_REVIEW"


def test_soft_cycle_and_dangling():
    graph = ConceptGraph(nodes=[dict(id=k,label=k) for k in ("a","b")], edges=[
        dict(src="a",dst="b",relation="related"),dict(src="b",dst="a",relation="related")])
    from deeptutor.book.agents.spine_synthesizer import _remove_cycles
    assert _remove_cycles(graph) == graph
    with pytest.raises(ValueError):
        _topological_sort([Chapter(title="A",prerequisites=["B"])], graph)

@pytest.mark.parametrize("kind,answer", [
    ("true_false",True),("written","Nêu cách tính."),("short_answer","8 V"),("numeric",0),
    ("multiple_choice",["A","B"]),("matching",{"A":"1","B":"2"})
])
def test_contracts(kind, answer):
    options = {"A":"Một","B":"Hai"} if kind in ("matching","multiple_choice") else {}
    q = dict(question_id="t",question_type=kind,question="Ghép các giá trị",explanation="Vì sao",options=options,correct_answer=answer)
    assert quiz.validate_question(q) == "NEEDS_REVIEW"
    assert quiz.validate_question(dict(q,correct_answer=None)) == "INVALID"


def test_duplicate_chapter_names_in_input():
    from deeptutor.book.agents.spine_synthesizer import SpineSynthesizer
    with pytest.raises(ValueError, match="alias"):
        SpineSynthesizer._coerce_chapters([{"title":"Ohm"},{"title":"OHM"},{"title":"U","prerequisites":["Ohm"]}],ConceptGraph())


def test_malformed_payload_cannot_crash_finalization():
    assert quiz.payload_status({"questions":42}, {}) == "INVALID"
    assert quiz.payload_status({"questions":[questions[1]]}, {"num_questions":"1"}) == "NEEDS_REVIEW"
    assert quiz.payload_status({"questions":[questions[1]]}, {"num_questions":3}) == "INVALID"
