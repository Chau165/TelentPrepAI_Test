"""Bounded checks for generated questions. A valid shape is never academic proof."""
import json
import re
import unicodedata
from typing import Literal
from fractions import Fraction

Verdict = Literal["INVALID", "NEEDS_REVIEW"]


def _text(value):
    return (isinstance(value, str) and 0 < len(value.strip()) <= 16000
            and value.strip().casefold() not in {"n/a", "null", "none", "tbd", "[failed]"}
            and "[generation failed]" not in value.casefold())


def compact(value):
    return re.sub(r"[\s$\\{}]", "", unicodedata.normalize("NFKC", value)).replace("−", "-")


def _degree(value):
    expr = compact(value.replace("²", "^2").replace("³", "^3"))
    if expr.count("=") != 1 or len(expr) > 128:
        return None
    coefficients = [0] * 10
    for sign, side in zip((1, -1), expr.split("=")):
        if not side:
            return None
        parts = re.findall(r"[+-]?[^+-]+", side)
        if "".join(parts) != side:
            return None
        for part in parts:
            term = re.fullmatch(r"([+-]?)([0-9]*)(x(?:\^([0-9]))?)?", part)
            if not term or not (term[2] or term[3]):
                return None
            power = int(term[4] or bool(term[3]))
            coefficients[power] += sign * (-1 if term[1] == "-" else 1) * int(term[2] or 1)
    return max((i for i, c in enumerate(coefficients) if c), default=0)


def _choice(stem, options, answer, explanation):
    if not _text(answer) or answer not in options:
        return False
    stated = re.findall(r"(?:đáp án|chọn|answer)\s*:?\s*([a-z])\b", explanation, re.I)
    if any(key.casefold() != answer.casefold() for key in stated):
        return False
    if "phương trình bậc hai" in stem.lower() and "nào" in stem.lower() and "không" not in stem.lower() and "dạng" not in stem.lower():
        degrees = {k: _degree(v) for k, v in options.items()}
        if None not in degrees.values():
            return [k for k, degree in degrees.items() if degree == 2] == [answer]
    expr = compact(stem)
    equations = re.findall(r"(?<![\d.+-])(\d{0,6})x([+-])(\d{0,6})y=(-?\d{1,8})(?!\d|[.,]\d)", expr)
    if len(equations) == 2 and any(k in stem.lower() for k in ("nghiệm", "giải hệ")):
        valid = []
        for k, value in options.items():
            pair = re.fullmatch(r"(?:\(|x=)(-?\d{1,8})[,;](?:y=)?(-?\d{1,8})\)?", compact(value))
            if not pair:
                return True
            x, y = map(int, pair.groups())
            if all(int(a or 1)*x + int(sign+(b or "1"))*y == int(c) for a,sign,b,c in equations):
                valid.append(k)
        return valid == [answer] and "không có nghiệm đúng" not in explanation.casefold()
    return True


def calculation(stem):
    """Return an exact value and unit only for a bounded, recognised problem."""
    text = compact(stem.replace(r"\,", "").replace(r"\text", "").replace(r"\Omega", "Ω").replace("²","^2"))
    if "biệtthức" in text.casefold():
        quadratic = re.search(r"(?<![\d.-])(\d{1,6})x\^2([+-]\d{1,6})x([+-]\d{1,6})=0(?!\d)",text)
        if quadratic:
            a,b,c = map(int,quadratic.groups())
            if a:
                return Fraction(b*b-4*a*c), ""
    if "cườngđộdòngđiện" in text.casefold():
        values = re.findall(r"([RU])=(\d{1,6})(Ω|V)",text)
        if len(values)==2:
            data = {(symbol,unit):int(n) for symbol,n,unit in values}
            r,u = data.get(("R","Ω")), data.get(("U","V"))
            if r and u is not None:
                return Fraction(u,r),"A"
    if "songsong" in text and "điệntrởtươngđương" in text.casefold():
        values = re.findall(r"R_[12]=(\d{1,6})Ω",text)
        if len(values)==2 and "R_1=" in text and "R_2=" in text:
            a,b = map(int,values)
            if a and b:
                return Fraction(a*b,a+b),"Ω"
    energy = re.search(r"(?<![\d.,])(\d{1,6})Wtrong(\d{1,6})giờtheokWh",text)
    if energy and "điệnnăng" in text.casefold():
        watts,hours = map(int,energy.groups())
        return Fraction(watts*hours,1000),"kWh"
    return None


def _consistent(q):
    expected = calculation(q["question"])
    if expected is None:
        return True
    for raw in (str(q["correct_answer"]), q["explanation"].rsplit("=",1)[-1]):
        text = compact(raw.replace(r"\,", "").replace(r"\text", "").replace(r"\Omega", "Ω"))
        result = re.fullmatch(r"([+-]?\d{1,16}(?:[.,]\d{1,12})?)(kWh|J|A|Ω|V|W)?\.?(?:\[TPAI-[\w-]+\])?",text)
        if result and (Fraction(result[1].replace(",",".")),result[2] or "") != expected:
            return False
    return True


def validate_question(q: object) -> Verdict:
    if not isinstance(q, dict) or not all(_text(q.get(k)) for k in ("question_id","question","explanation","question_type")):
        return "INVALID"
    kind, value, options = q["question_type"], q.get("correct_answer"), q.get("options", {})
    if not isinstance(options, dict) or len(options) > 32:
        return "INVALID"
    if any(not _text(k) or k.strip() != k or not _text(v) for k,v in options.items()):
        return "INVALID"
    if len({k.casefold() for k in options}) != len(options) or len({v.strip() for v in options.values()}) != len(options):
        return "INVALID"
    if kind in ("choice", "single_choice") or (kind == "concept" and options):
        valid = len(options) >= 2 and _choice(q["question"], options, value, q["explanation"])
    elif kind == "multiple_choice":
        valid = (len(options) >= 2 and isinstance(value, list) and 0 < len(value) <= len(options)
                 and all(_text(k) and k in options for k in value) and len(set(value)) == len(value))
    elif kind == "matching":
        valid = (len(options) >= 2 and isinstance(value, dict) and value.keys() == options.keys()
                 and all(_text(v) for v in value.values()) and len(set(value.values())) == len(value))
    elif kind == "numeric":
        valid = type(value) in (float, int, str) and bool(re.fullmatch(r"[+-]?\d{1,32}(?:[.,]\d{1,32})?", str(value)))
    elif kind in ("true_false","concept"):
        valid = isinstance(value, bool) or (_text(value) and value.casefold() in ("true","false","đúng","sai"))
    elif kind in ("fill_in_blank","fill_in","written","short_answer"):
        valid = _text(value)
    else:
        valid = False
    if valid and kind in ("numeric","fill_in","fill_in_blank"):
        valid = _consistent(q)
    return "NEEDS_REVIEW" if valid else "INVALID"


def quiz_status(questions, required):
    if not isinstance(questions, list) or not 1 <= len(questions) <= 8 or len(questions) != required:
        return "INVALID"
    if any(validate_question(q) == "INVALID" for q in questions):
        return "INVALID"
    return "NEEDS_REVIEW" if len({q["question_id"].strip() for q in questions}) == required else "INVALID"


def verify_quote(anchor, claim, block_id, digest, pages, chunks, kb, document):
    """Exact quotation only. The caller supplies the trusted PDF and KB context."""
    if not isinstance(anchor, dict) or not _text(claim) or not re.fullmatch("[a-fA-F0-9]{64}", digest):
        return False
    page = anchor.get("pdf_page")
    quote = anchor.get("quote")
    if type(page) is not int or not 1 <= page <= len(pages) or not _text(quote):
        return False
    if any(not expected or anchor.get(key) != expected for key, expected in (
        ("block_id", block_id), ("source_document_sha256", digest), ("kb_name", kb), ("document_id", document)
    )):
        return False
    chunk = anchor.get("chunk_id")
    if not _text(chunk) or chunk not in chunks:
        return False

    def normalize(s):
        return " ".join(unicodedata.normalize("NFC", s).split())

    text = normalize(quote)
    return text == normalize(claim) and text in normalize(pages[page-1]) and text in normalize(chunks[chunk])


_CITATION_LEAK = re.compile(r"\[TPAI-[\w-]+\]|chunk[_-]?id\s*[:=]?\s*[\w./\\-]+", re.I)
_LOCAL_PATH = re.compile(r"[A-Za-z]:\\[^\s\"'<>]+|/(?:home|Users|var|tmp)/[^\s\"'<>]+")


def sanitize_learner_text(text):
    """Xóa citation-id và đường dẫn cục bộ lọt vào văn bản hiển thị cho học viên."""
    if not isinstance(text, str):
        return text
    cleaned = _CITATION_LEAK.sub("", text)
    cleaned = _LOCAL_PATH.sub("", cleaned)
    return re.sub(r"[ \t]{2,}", " ", cleaned)


_EXTERNAL_REF = re.compile(
    r"(?:src|href)\s*=\s*[\"']\s*(?:https?:)?//|url\(\s*[\"']?\s*(?:https?:)?//|javascript\s*:",
    re.I,
)


def interactive_safety(code, render_type):
    """Kiểm tra payload hình/tương tác có an toàn để lưu trữ hay không.

    Trả về (an_toàn, [lý do]). HTML tự chứa với script nội bộ vẫn được coi là
    cần sandbox khi hiển thị, nhưng tài nguyên ngoài, iframe/object/form và
    javascript: URL bị chặn ngay từ tầng sinh. SVG cấm script, foreignObject
    và trình xử lý sự kiện.
    """
    text = str(code or "")
    kind = str(render_type or "").casefold()
    reasons: list[str] = []
    if not text.strip():
        return False, ["payload rỗng"]
    if kind == "svg":
        if "<script" in text.casefold():
            reasons.append("SVG chứa <script>")
        if "<foreignobject" in text.casefold():
            reasons.append("SVG chứa <foreignObject>")
        if re.search(r"\bon\w+\s*=", text, re.I):
            reasons.append("SVG chứa trình xử lý sự kiện on*")
        for url in re.findall(r"(?:href|xlink:href)\s*=\s*[\"']([^\"']+)[\"']", text, re.I):
            if not (url.startswith("#") or url.startswith("data:image/")):
                reasons.append(f"SVG tham chiếu ngoài: {url[:60]}")
    elif kind == "html":
        if _EXTERNAL_REF.search(text):
            reasons.append("HTML tham chiếu tài nguyên ngoài hoặc javascript:")
        low = text.casefold()
        for tag in ("<iframe", "<object", "<embed", "<form"):
            if tag in low:
                reasons.append(f"HTML chứa {tag}")
        if "document.cookie" in low:
            reasons.append("HTML truy cập document.cookie")
    elif kind == "mermaid":
        if "javascript:" in text.casefold():
            reasons.append("Mermaid chứa javascript:")
        for line in text.splitlines():
            if line.strip().lower().startswith("click") and re.search(r"https?://", line):
                reasons.append("Mermaid click tới URL ngoài")
                break
    else:
        if "javascript:" in text.casefold():
            reasons.append("Payload chứa javascript:")
    return (not reasons), reasons


def payload_safety(payload):
    """Đánh giá an toàn cho payload khối figure/interactive/animation."""
    if not isinstance(payload, dict):
        return {"safe": False, "reasons": ["payload không phải đối tượng"], "requires_sandbox": False}
    code = payload.get("code")
    content = code.get("content", "") if isinstance(code, dict) else (code if isinstance(code, str) else "")
    if not content:
        content = str(payload.get("mermaid") or "")
    render_type = str(payload.get("render_type") or (code.get("language") if isinstance(code, dict) else "") or "").casefold()
    if render_type == "javascript":
        render_type = "chartjs"
    if not render_type and content:
        low = content.casefold()
        if "<svg" in low:
            render_type = "svg"
        elif "<html" in low or "<script" in low or "<!doctype" in low:
            render_type = "html"
    safe, reasons = interactive_safety(content, render_type) if content else (False, ["thiếu nội dung hình"])
    return {"safe": safe, "reasons": reasons, "requires_sandbox": render_type == "html"}


def evaluate_book_gate(pages, chapters, manifest=None, concept_graph=None):
    """Cổng học thuật độc lập với biên dịch kỹ thuật.

    ``pages``/``chapters`` nhận dict (JSON đã xuất) hoặc đối tượng mô hình.
    Sách chỉ đạt NEEDS_REVIEW khi không có câu hỏi hỏng, không thiếu mục nguồn
    bắt buộc, không đảo ngược tiên quyết và không có payload không an toàn.
    Hàm này không bao giờ tự cấp ACADEMIC_VERIFIED.
    """
    from .prerequisites import hints_from_manifest, validate_prerequisites
    from .source_manifest import coverage_audit

    blockers: list[str] = []
    candidates: list[tuple[str, str]] = []

    def _get(obj, key, default=None):
        if isinstance(obj, dict):
            return obj.get(key, default)
        value = getattr(obj, key, default)
        if value is None and getattr(obj, "__pydantic_extra__", None):
            return obj.__pydantic_extra__.get(key, default)
        return value

    for page in pages or []:
        page_id = str(_get(page, "id", "") or "")
        for index, block in enumerate(_get(page, "blocks", []) or []):
            block_id = str(_get(block, "id", "") or "")
            block_type = str(_get(block, "type", "") or "")
            payload = _get(block, "payload", {}) or {}
            params = _get(block, "params", {}) or {}
            pointer = f"{page_id}#blocks/{index} ({block_id})"
            if block_type == "quiz":
                if payload_status(payload if isinstance(payload, dict) else {}, params if isinstance(params, dict) else {}) == "INVALID":
                    blockers.append(f"invalid_quiz:{pointer}")
            if block_type in ("figure", "interactive", "animation"):
                safety = payload_safety(payload)
                if not safety["safe"]:
                    blockers.append(f"unsafe_payload:{pointer}: {'; '.join(safety['reasons'][:3])}")
            candidates.append((pointer, json.dumps(payload, ensure_ascii=False, default=str)))
            questions = payload.get("questions") if isinstance(payload, dict) else None
            if isinstance(questions, list):
                for qi, question in enumerate(questions):
                    if isinstance(question, dict):
                        candidates.append((f"{pointer}/payload/questions/{qi}",
                                           " ".join(str(question.get(k, "")) for k in ("question", "correct_answer", "explanation"))))

    coverage = None
    if manifest:
        coverage = coverage_audit(manifest, candidates)
        blockers.extend(f"source_coverage:{b}" for b in coverage["blockers"])

    prereq = validate_prerequisites(chapters or [], concept_graph=concept_graph,
                                    hints=hints_from_manifest([manifest]) if manifest else None)
    for violation in prereq["violations"]:
        blockers.append(f"prerequisite:{violation['code']}: {violation['detail']}")

    blocked = bool(blockers)
    return {
        "compilation_status": "TECHNICALLY_COMPILED",
        "academic_status": "BLOCKED" if blocked else "NEEDS_REVIEW",
        "academic_gate": "ACADEMIC_BLOCKED" if blocked else "NEEDS_REVIEW",
        "academic_blocked": blocked,
        "blockers": blockers,
        "coverage": ({"covered": coverage["covered"], "required_total": coverage["required_total"],
                      "blocked": coverage["blocked"]} if coverage else None),
        "prerequisite_violations": len(prereq["violations"]),
    }


def payload_status(payload, params):
    questions = payload.get("questions") if isinstance(payload, dict) else None
    if not isinstance(questions, list):
        return "INVALID"
    expected = params.get("num_questions", len(questions))
    if isinstance(expected, str) and re.fullmatch("[1-8]", expected):
        expected = int(expected)
    return quiz_status(questions, expected) if type(expected) is int else "INVALID"
