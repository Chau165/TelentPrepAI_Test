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


def _to_fraction(val) -> Fraction | None:
    if isinstance(val, bool) or val is None:
        return None
    if isinstance(val, Fraction):
        return val
    if isinstance(val, int):
        return Fraction(val)
    if isinstance(val, float):
        if val != val or val in (float("inf"), float("-inf")):
            return None
        return Fraction(str(val))
    text = str(val).strip().replace(" ", "").replace(",", ".")
    if not text:
        return None
    if re.fullmatch(r"[+-]?\d+(?:\.\d+)?(?:/\d+)?", text):
        try:
            return Fraction(text)
        except (ValueError, ZeroDivisionError):
            return None
    return None


def _norm_unit(unit: str | None) -> str:
    u = unicodedata.normalize("NFKC", str(unit or "")).strip().replace(" ", "")
    return {
        "ohm": "Ω", "ôn": "Ω", "ôm": "Ω", "ω": "Ω",
        "watt": "W", "ampe": "A", "volt": "V", "joule": "J",
        "giờ": "h", "gio": "h", "giây": "s", "giay": "s",
        "kvnd": "kVND", "nghìnđồng": "kVND", "nghindong": "kVND",
        "vnd": "VND", "đồng": "VND", "dong": "VND", "đ": "VND",
    }.get(u.casefold(), u)


_UNIT_SCALE = {
    ("kW", "W"): Fraction(1000),
    ("W", "kW"): Fraction(1, 1000),
    ("h", "s"): Fraction(3600),
    ("s", "h"): Fraction(1, 3600),
    ("kWh", "J"): Fraction(3600000),
    ("J", "kWh"): Fraction(1, 3600000),
    ("kVND", "VND"): Fraction(1000),
    ("VND", "kVND"): Fraction(1, 1000),
}


def convert_unit(value, from_unit: str, to_unit: str) -> Fraction | None:
    num = _to_fraction(value)
    if num is None:
        return None
    fu, tu = _norm_unit(from_unit), _norm_unit(to_unit)
    if fu.casefold() == tu.casefold():
        return num
    scale = _UNIT_SCALE.get((fu, tu))
    return num * scale if scale is not None else None


def verify_math_parabola(a, xs, claimed_ys, point=None, claimed_on_graph=None) -> dict:
    fa = _to_fraction(a)
    if fa is None or fa == 0:
        return {"status": "INCONCLUSIVE", "oracle": "math_parabola_v1", "reason": "a must be nonzero rational."}
    if len(xs) != len(claimed_ys):
        return {"status": "INCORRECT", "oracle": "math_parabola_v1", "reason": "Input/output lengths differ."}
    expected_ys = []
    for x, cy in zip(xs, claimed_ys):
        fx, fcy = _to_fraction(x), _to_fraction(cy)
        if fx is None or fcy is None:
            return {"status": "INCONCLUSIVE", "oracle": "math_parabola_v1", "reason": "Non-numeric parabola value."}
        ey = fa * fx * fx
        expected_ys.append(str(ey))
        if ey != fcy:
            return {"status": "INCORRECT", "oracle": "math_parabola_v1", "expected_ys": expected_ys, "reason": f"At x={fx}, expected y={ey}, got {fcy}."}
    if point is not None and claimed_on_graph is not None:
        px, py = _to_fraction(point[0]), _to_fraction(point[1])
        if px is None or py is None:
            return {"status": "INCONCLUSIVE", "oracle": "math_parabola_v1", "reason": "Invalid point coordinates."}
        actual_on = (fa * px * px == py)
        if bool(claimed_on_graph) != actual_on:
            return {"status": "INCORRECT", "oracle": "math_parabola_v1", "expected_on_graph": actual_on, "reason": f"Point ({px},{py}) on graph is {actual_on}, claimed {claimed_on_graph}."}
    return {"status": "VERIFIED", "oracle": "math_parabola_v1", "expected_ys": expected_ys}


def verify_quadratic_viete(a, b, c, *, claimed_roots=None, claimed_sum=None, claimed_product=None, claimed_diff_sq=None) -> dict:
    fa, fb, fc = _to_fraction(a), _to_fraction(b), _to_fraction(c)
    if fa is None or fb is None or fc is None or fa == 0:
        return {"status": "INCONCLUSIVE", "oracle": "math_quadratic_viete_v1", "reason": "Invalid quadratic coefficients."}
    disc = fb * fb - 4 * fa * fc
    expected_sum = -fb / fa
    expected_prod = fc / fa
    expected_diff_sq = expected_sum * expected_sum - 4 * expected_prod
    derived = {"discriminant": str(disc), "sum": str(expected_sum), "product": str(expected_prod), "diff_sq": str(expected_diff_sq)}
    if claimed_roots is not None:
        if disc < 0:
            return {"status": "INCORRECT", "oracle": "math_quadratic_viete_v1", "derived": derived, "reason": "Negative discriminant has no real roots."}
        roots_f = [_to_fraction(r) for r in claimed_roots]
        if any(r is None for r in roots_f) or not roots_f:
            return {"status": "INCONCLUSIVE", "oracle": "math_quadratic_viete_v1", "derived": derived, "reason": "Unparseable roots."}
        if any(fa * r * r + fb * r + fc != 0 for r in roots_f):
            return {"status": "INCORRECT", "oracle": "math_quadratic_viete_v1", "derived": derived, "reason": "Claimed root does not satisfy equation."}
        if disc > 0 and len({r for r in roots_f}) != 2:
            return {"status": "INCORRECT", "oracle": "math_quadratic_viete_v1", "derived": derived, "reason": "Distinct real roots expected when discriminant > 0."}
    for label, claimed, expected in (
        ("sum", claimed_sum, expected_sum),
        ("product", claimed_product, expected_prod),
        ("diff_sq", claimed_diff_sq, expected_diff_sq),
    ):
        if claimed is not None:
            cv = _to_fraction(claimed)
            if cv is None:
                return {"status": "INCONCLUSIVE", "oracle": "math_quadratic_viete_v1", "derived": derived, "reason": f"Unparseable {label}."}
            if cv != expected:
                return {"status": "INCORRECT", "oracle": "math_quadratic_viete_v1", "derived": derived, "reason": f"{label}: expected {expected}, got {cv}."}
    return {"status": "VERIFIED", "oracle": "math_quadratic_viete_v1", "derived": derived}


def verify_linear_system_2x2(a1, b1, c1, a2, b2, c2, *, claimed_x=None, claimed_y=None) -> dict:
    vals = [_to_fraction(v) for v in (a1, b1, c1, a2, b2, c2)]
    if any(v is None for v in vals):
        return {"status": "INCONCLUSIVE", "oracle": "math_linear_system_2x2_v1", "reason": "Invalid system coefficients."}
    fa1, fb1, fc1, fa2, fb2, fc2 = vals
    det = fa1 * fb2 - fa2 * fb1
    if det == 0:
        return {"status": "INCONCLUSIVE", "oracle": "math_linear_system_2x2_v1", "reason": "Singular system (det=0)."}
    ex = (fc1 * fb2 - fc2 * fb1) / det
    ey = (fa1 * fc2 - fa2 * fc1) / det
    fx, fy = _to_fraction(claimed_x), _to_fraction(claimed_y)
    if fx is None or fy is None:
        return {"status": "INCORRECT", "oracle": "math_linear_system_2x2_v1", "expected": {"x": str(ex), "y": str(ey)}, "reason": "Missing x or y solution."}
    if fx != ex or fy != ey:
        return {"status": "INCORRECT", "oracle": "math_linear_system_2x2_v1", "expected": {"x": str(ex), "y": str(ey)}, "reason": f"Expected ({ex}, {ey}), got ({fx}, {fy})."}
    return {"status": "VERIFIED", "oracle": "math_linear_system_2x2_v1", "expected": {"x": str(ex), "y": str(ey)}}


def verify_ohm(*, u=None, i=None, r=None, claimed_value=None, claimed_unit=None) -> dict:
    fu, fi, fr, cv = _to_fraction(u), _to_fraction(i), _to_fraction(r), _to_fraction(claimed_value)
    if cv is None:
        return {"status": "INCORRECT", "oracle": "physics_ohm_v1", "reason": "Missing claimed numeric value."}
    if fu is not None and fr is not None and fi is None:
        if fr == 0:
            return {"status": "INCONCLUSIVE", "oracle": "physics_ohm_v1", "reason": "Zero resistance."}
        expected, unit = fu / fr, "A"
    elif fi is not None and fr is not None and fu is None:
        expected, unit = fi * fr, "V"
    elif fu is not None and fi is not None and fr is None:
        if fi == 0:
            return {"status": "INCONCLUSIVE", "oracle": "physics_ohm_v1", "reason": "Zero current."}
        expected, unit = fu / fi, "Ω"
    else:
        return {"status": "INCONCLUSIVE", "oracle": "physics_ohm_v1", "reason": "Supply exactly two of U, I, R."}
    if _norm_unit(claimed_unit).casefold() != unit.casefold():
        return {"status": "INCORRECT", "oracle": "physics_ohm_v1", "expected": f"{expected} {unit}", "reason": f"Unit mismatch: got {claimed_unit!r}, expected {unit!r}."}
    if cv != expected:
        return {"status": "INCORRECT", "oracle": "physics_ohm_v1", "expected": f"{expected} {unit}", "reason": f"Expected {expected}, got {cv}."}
    return {"status": "VERIFIED", "oracle": "physics_ohm_v1", "expected": f"{expected} {unit}"}


def verify_series_circuit(r1, r2, *, u=None, claimed_req=None, claimed_req_unit="Ω", claimed_i=None, claimed_i_unit="A") -> dict:
    f1, f2 = _to_fraction(r1), _to_fraction(r2)
    if f1 is None or f2 is None or f1 <= 0 or f2 <= 0:
        return {"status": "INCONCLUSIVE", "oracle": "physics_series_v1", "reason": "Positive resistances required."}
    req = f1 + f2
    creq = _to_fraction(claimed_req)
    if creq is None or _norm_unit(claimed_req_unit) != "Ω" or creq != req:
        return {"status": "INCORRECT", "oracle": "physics_series_v1", "expected_req": f"{req} Ω", "reason": "Series Req missing, wrong value, or wrong unit."}
    if u is not None:
        fu = _to_fraction(u)
        ei = fu / req if fu is not None else None
        ci = _to_fraction(claimed_i)
        if ei is None or ci is None or _norm_unit(claimed_i_unit) != "A" or ci != ei:
            return {"status": "INCORRECT", "oracle": "physics_series_v1", "expected_req": f"{req} Ω", "expected_i": f"{ei} A", "reason": "Series current missing, wrong value, or wrong unit."}
        return {"status": "VERIFIED", "oracle": "physics_series_v1", "expected_req": f"{req} Ω", "expected_i": f"{ei} A"}
    return {"status": "VERIFIED", "oracle": "physics_series_v1", "expected_req": f"{req} Ω"}


def verify_parallel_resistors(r1, r2, *, claimed_req=None, claimed_req_unit="Ω") -> dict:
    f1, f2 = _to_fraction(r1), _to_fraction(r2)
    if f1 is None or f2 is None or f1 <= 0 or f2 <= 0:
        return {"status": "INCONCLUSIVE", "oracle": "physics_parallel_v1", "reason": "Positive resistances required."}
    req = (f1 * f2) / (f1 + f2)
    creq = _to_fraction(claimed_req)
    if creq is None or _norm_unit(claimed_req_unit) != "Ω" or creq != req:
        return {"status": "INCORRECT", "oracle": "physics_parallel_v1", "expected_req": f"{req} Ω", "reason": f"Expected {req} Ω, got {claimed_req} {claimed_req_unit}."}
    return {"status": "VERIFIED", "oracle": "physics_parallel_v1", "expected_req": f"{req} Ω"}


def verify_electric_power(*, u=None, i=None, r=None, claimed_p=None, claimed_unit="W") -> dict:
    fu, fi, fr, cp = _to_fraction(u), _to_fraction(i), _to_fraction(r), _to_fraction(claimed_p)
    if cp is None:
        return {"status": "INCORRECT", "oracle": "physics_power_v1", "reason": "Missing claimed power."}
    if fu is not None and fi is not None:
        ep = fu * fi
    elif fi is not None and fr is not None:
        ep = fi * fi * fr
    elif fu is not None and fr is not None and fr != 0:
        ep = (fu * fu) / fr
    else:
        return {"status": "INCONCLUSIVE", "oracle": "physics_power_v1", "reason": "Insufficient power inputs."}
    if _norm_unit(claimed_unit) != "W":
        return {"status": "INCORRECT", "oracle": "physics_power_v1", "expected_p": f"{ep} W", "reason": f"Expected unit W, got {claimed_unit!r}."}
    if cp != ep:
        return {"status": "INCORRECT", "oracle": "physics_power_v1", "expected_p": f"{ep} W", "reason": f"Expected {ep} W, got {cp} W."}
    return {"status": "VERIFIED", "oracle": "physics_power_v1", "expected_p": f"{ep} W"}


def verify_electric_energy(power_w, time_h, *, claimed_kwh=None, claimed_j=None) -> dict:
    fp, ft = _to_fraction(power_w), _to_fraction(time_h)
    if fp is None or ft is None or fp < 0 or ft < 0:
        return {"status": "INCONCLUSIVE", "oracle": "physics_energy_v1", "reason": "Non-negative W and h required."}
    expected_kwh = (fp * ft) / Fraction(1000)
    expected_j = expected_kwh * Fraction(3600000)
    if claimed_kwh is not None:
        ck = _to_fraction(claimed_kwh)
        if ck is None or ck != expected_kwh:
            return {"status": "INCORRECT", "oracle": "physics_energy_v1", "expected_kwh": str(expected_kwh), "expected_j": str(expected_j), "reason": f"kWh mismatch: expected {expected_kwh}, got {claimed_kwh}."}
    if claimed_j is not None:
        cj = _to_fraction(claimed_j)
        if cj is None or cj != expected_j:
            return {"status": "INCORRECT", "oracle": "physics_energy_v1", "expected_kwh": str(expected_kwh), "expected_j": str(expected_j), "reason": f"J mismatch: expected {expected_j}, got {claimed_j}."}
    if claimed_kwh is None and claimed_j is None:
        return {"status": "INCORRECT", "oracle": "physics_energy_v1", "expected_kwh": str(expected_kwh), "expected_j": str(expected_j), "reason": "No claimed energy values provided."}
    return {"status": "VERIFIED", "oracle": "physics_energy_v1", "expected_kwh": str(expected_kwh), "expected_j": str(expected_j)}


_VALID_REUSE_TYPES = {"PRIMARY", "REVISION", "PREREQUISITE_RECALL", "CUMULATIVE_ASSESSMENT"}


def validate_question_ownership(pages, chapters, manifest=None) -> dict:
    """Kiểm tra quyền sở hữu câu hỏi, trùng lặp nội dung, va chạm ID và tái sử dụng xuyên chương."""
    violations: list[dict] = []
    manifest_exercises: set[str] = set()
    if manifest:
        for item in manifest.get("items", []):
            if item.get("kind") == "EXERCISE":
                manifest_exercises.add(str(item.get("id")))

    seen_instance_ids: dict[str, str] = {}
    qid_hashes: dict[str, tuple[str, str]] = {}
    prompt_to_qid: dict[str, tuple[str, str]] = {}
    item_owners: dict[str, set[str]] = {}
    owned_items_seen: set[str] = set()
    total_questions = 0

    def _get(obj, key, default=None):
        if isinstance(obj, dict):
            return obj.get(key, default)
        val = getattr(obj, key, default)
        if val is None and getattr(obj, "__pydantic_extra__", None):
            return obj.__pydantic_extra__.get(key, default)
        return val

    for page in pages or []:
        page_id = str(_get(page, "id", "") or "")
        page_ch = str(_get(page, "chapter_id", "") or "")
        for block in _get(page, "blocks", []) or []:
            block_id = str(_get(block, "id", "") or "")
            payload = _get(block, "payload", {}) or {}
            if not isinstance(payload, dict):
                continue
            questions = payload.get("questions")
            if not isinstance(questions, list):
                continue
            for qi, q in enumerate(questions):
                if not isinstance(q, dict):
                    continue
                total_questions += 1
                pointer = f"{page_id}/{block_id}/q{qi}"
                qid = str(q.get("question_id") or "").strip()
                instance_id = str(q.get("question_instance_id") or "").strip()
                src_item_id = str(q.get("source_item_id") or "").strip()
                if not src_item_id and isinstance(q.get("source_item_ids"), list) and q["source_item_ids"]:
                    src_item_id = str(q["source_item_ids"][0] or "").strip()
                owner_ch = str(q.get("primary_owner_chapter_id") or "").strip()
                placement_ch = str(q.get("placement_chapter_id") or page_ch).strip()
                reuse_type = str(q.get("reuse_type") or "").strip().upper()
                reuse_reason = str(q.get("reuse_reason") or "").strip()
                content_hash = str(q.get("content_hash") or "").strip()
                prompt_norm = compact(str(q.get("question") or "")).casefold()
                if not content_hash:
                    content_hash = f"prompt:{prompt_norm}:{compact(str(q.get('correct_answer') or '')).casefold()}"

                if instance_id:
                    if instance_id in seen_instance_ids:
                        violations.append({"code": "DUPLICATE_QUESTION_INSTANCE_ID", "pointer": pointer, "detail": f"question_instance_id {instance_id!r} bị trùng với {seen_instance_ids[instance_id]}."})
                    else:
                        seen_instance_ids[instance_id] = pointer

                if qid:
                    if qid in qid_hashes and qid_hashes[qid][0] != content_hash:
                        violations.append({"code": "QUESTION_ID_CONTENT_DIVERGENCE", "pointer": pointer, "detail": f"question_id {qid!r} có nội dung khác nhau giữa {qid_hashes[qid][1]} và {pointer}."})
                    else:
                        qid_hashes.setdefault(qid, (content_hash, pointer))

                if prompt_norm:
                    if prompt_norm in prompt_to_qid and prompt_to_qid[prompt_norm][0] != qid:
                        violations.append({"code": "DUPLICATE_PROMPT_DIFFERENT_ID", "pointer": pointer, "detail": f"Đề bài trùng với {prompt_to_qid[prompt_norm][1]} nhưng khác question_id ({prompt_to_qid[prompt_norm][0]!r} vs {qid!r})."})
                    else:
                        prompt_to_qid.setdefault(prompt_norm, (qid, pointer))

                if src_item_id:
                    owned_items_seen.add(src_item_id)
                    if owner_ch:
                        item_owners.setdefault(src_item_id, set()).add(owner_ch)
                    if owner_ch and placement_ch and placement_ch != owner_ch:
                        if reuse_type not in (_VALID_REUSE_TYPES - {"PRIMARY"}) or not reuse_reason:
                            violations.append({"code": "UNJUSTIFIED_CROSS_CHAPTER_REUSE", "pointer": pointer, "detail": f"Câu {src_item_id!r} sở hữu bởi {owner_ch!r} bị đặt sang {placement_ch!r} không có reuse_type/reuse_reason hợp lệ."})
                    elif not owner_ch and manifest_exercises and src_item_id in manifest_exercises:
                        violations.append({"code": "MISSING_PRIMARY_OWNER", "pointer": pointer, "detail": f"Câu nguồn {src_item_id!r} thiếu primary_owner_chapter_id."})

                prov = q.get("provenance")
                if isinstance(prov, dict):
                    origin = str(prov.get("origin") or "").upper()
                    if origin == "AI_ADDED" and src_item_id:
                        violations.append({"code": "CONFLICTING_PROVENANCE", "pointer": pointer, "detail": f"Câu {qid!r} ghi AI_ADDED nhưng vẫn gắn source_item_id {src_item_id!r}."})

    for item_id, owners in item_owners.items():
        if len(owners) > 1:
            violations.append({"code": "MULTIPLE_PRIMARY_OWNERS", "pointer": item_id, "detail": f"Mục nguồn {item_id!r} có nhiều chương chủ sở hữu: {sorted(owners)}."})

    if not seen_instance_ids and total_questions > len(qid_hashes) and qid_hashes:
        violations.append({"code": "LEGACY_DUPLICATE_QUESTION_ID", "pointer": "book", "detail": f"{total_questions} lượt câu hỏi chỉ có {len(qid_hashes)} question_id duy nhất (thiếu question_instance_id và reuse metadata)."})

    for ex_id in sorted(manifest_exercises - owned_items_seen):
        violations.append({"code": "ORPHAN_SOURCE_EXERCISE", "pointer": ex_id, "detail": f"Bài tập nguồn {ex_id!r} chưa được gán vào câu hỏi nào trong sách."})

    return {
        "valid": not violations,
        "total_questions": total_questions,
        "unique_question_ids": len(qid_hashes),
        "violations": violations,
    }


def grade_quiz_answer(question: dict, user_answer, *, default_tolerance: float = 0.0) -> dict:
    """Chấm điểm xác định phía máy chủ; không tin cờ is_correct từ trình duyệt."""
    qtype = str(question.get("question_type") or "").casefold()
    expected = question.get("correct_answer")
    if qtype in ("written", "essay"):
        return {"is_correct": None, "method": "MANUAL_REVIEW_REQUIRED", "feedback": "Câu tự luận cần giáo viên hoặc tự đối chiếu rubric."}
    if qtype in ("choice", "single_choice") or (qtype == "concept" and question.get("options")):
        ok = str(user_answer or "").strip().casefold() == str(expected or "").strip().casefold()
        return {"is_correct": ok, "method": "EXACT_OPTION", "feedback": "Đúng." if ok else "Chưa đúng."}
    if qtype == "multiple_choice":
        if not isinstance(user_answer, list) or not isinstance(expected, list):
            return {"is_correct": False, "method": "EXACT_OPTION_SET", "feedback": "Định dạng lựa chọn không hợp lệ."}
        ok = {str(x).strip().casefold() for x in user_answer} == {str(x).strip().casefold() for x in expected}
        return {"is_correct": ok, "method": "EXACT_OPTION_SET", "feedback": "Đúng." if ok else "Tập lựa chọn chưa khớp."}
    if qtype == "true_false":
        def _b(v):
            if isinstance(v, bool):
                return v
            s = str(v or "").strip().casefold()
            if s in ("true", "đúng", "dung", "1"):
                return True
            if s in ("false", "sai", "0"):
                return False
            return None
        ub, eb = _b(user_answer), _b(expected)
        ok = ub is not None and eb is not None and ub == eb
        return {"is_correct": ok, "method": "BOOLEAN", "feedback": "Đúng." if ok else "Chưa đúng."}
    if qtype == "matching":
        if not isinstance(user_answer, dict) or not isinstance(expected, dict):
            return {"is_correct": False, "method": "MATCHING_MAP", "feedback": "Cần ánh xạ đầy đủ các cặp."}
        ok = {k: str(v).strip().casefold() for k, v in user_answer.items()} == {k: str(v).strip().casefold() for k, v in expected.items()}
        return {"is_correct": ok, "method": "MATCHING_MAP", "feedback": "Đúng." if ok else "Có cặp ghép chưa chính xác."}
    if qtype in ("numeric", "fill_in", "fill_in_blank", "short_answer"):
        exp_m = re.fullmatch(r"\s*([+-]?\d+(?:[.,]\d+)?)\s*([^\d\s]*)\s*", str(expected or ""))
        usr_m = re.fullmatch(r"\s*([+-]?\d+(?:[.,]\d+)?)\s*([^\d\s]*)\s*", str(user_answer or ""))
        if exp_m and usr_m:
            ev = _to_fraction(exp_m.group(1))
            uv = _to_fraction(usr_m.group(1))
            eu = _norm_unit(question.get("unit") or exp_m.group(2))
            uu = _norm_unit(usr_m.group(2))
            if eu and uu.casefold() != eu.casefold():
                return {"is_correct": False, "method": "NUMERIC_WITH_UNIT", "feedback": f"Sai đơn vị (kỳ vọng {eu})."}
            tol = _to_fraction(question.get("tolerance", default_tolerance)) or Fraction(0)
            ok = ev is not None and uv is not None and abs(uv - ev) <= tol
            return {"is_correct": ok, "method": "NUMERIC_WITH_UNIT", "feedback": "Đúng." if ok else "Giá trị chưa đúng."}
        ok = compact(str(user_answer or "")).casefold() == compact(str(expected or "")).casefold()
        return {"is_correct": ok, "method": "NORMALIZED_TEXT", "feedback": "Đúng." if ok else "Chưa đúng."}
    return {"is_correct": None, "method": "UNSUPPORTED_TYPE", "feedback": "Loại câu hỏi chưa có bộ chấm tự động."}


_EXTERNAL_REF = re.compile(
    r"(?:src|href|srcdoc)\s*=\s*[\"']\s*(?:https?:)?//|url\(\s*[\"']?\s*(?:https?:)?//|javascript\s*:|data\s*:\s*text/html|@import\b",
    re.I,
)

_HTML_UNSAFE_SINK = re.compile(
    r"\b(?:window\.(?:parent|top)|parent\.postMessage|localStorage|sessionStorage|document\.cookie|indexedDB|XMLHttpRequest|WebSocket|sendBeacon)\b|\b(?:fetch|eval|Function)\s*\(",
    re.I,
)


def interactive_safety(code, render_type):
    """Kiểm tra payload hình/tương tác có an toàn để lưu trữ hay không."""
    text = str(code or "")
    kind = str(render_type or "").casefold()
    reasons: list[str] = []
    if not text.strip():
        return False, ["payload rỗng"]
    if kind == "svg":
        low = text.casefold()
        for bad_tag, label in (
            ("<script", "<script>"),
            ("<foreignobject", "<foreignObject>"),
            ("<feimage", "<feImage>"),
            ("<iframe", "<iframe>"),
            ("<object", "<object>"),
            ("<embed", "<embed>"),
        ):
            if bad_tag in low:
                reasons.append(f"SVG chứa {label}")
        if re.search(r"\bon\w+\s*=", text, re.I):
            reasons.append("SVG chứa trình xử lý sự kiện on*")
        if re.search(r"attributeName\s*=\s*[\"']\s*(?:on\w+|(?:xlink:)?href)\s*[\"']", text, re.I):
            reasons.append("SVG animate/set thay đổi thuộc tính nguy hiểm")
        if re.search(r"@import\b|url\(\s*[\"']?\s*(?:https?:)?//|data\s*:\s*text/html|javascript\s*:", text, re.I):
            reasons.append("SVG chứa CSS/URL nguy hiểm")
        for url in re.findall(r"(?:href|xlink:href)\s*=\s*[\"']([^\"']+)[\"']", text, re.I):
            if not (url.startswith("#") or url.startswith("data:image/")):
                reasons.append(f"SVG tham chiếu ngoài: {url[:60]}")
    elif kind == "html":
        if _EXTERNAL_REF.search(text):
            reasons.append("HTML tham chiếu tài nguyên ngoài, @import, srcdoc hoặc javascript:")
        if _HTML_UNSAFE_SINK.search(text):
            reasons.append("HTML truy cập parent/top, storage, mạng hoặc eval/Function")
        low = text.casefold()
        for tag in ("<iframe", "<object", "<embed", "<form", "http-equiv=\"refresh\"", "http-equiv='refresh'", "srcdoc="):
            if tag in low:
                reasons.append(f"HTML chứa {tag}")
    elif kind == "mermaid":
        low = text.casefold()
        if "javascript:" in low or "<script" in low:
            reasons.append("Mermaid chứa javascript: hoặc <script>")
        if "%%{" in text:
            reasons.append("Mermaid chứa directive %%{...}%% không an toàn")
        for line in text.splitlines():
            stripped = line.strip().lower()
            if stripped.startswith("click") and (re.search(r"https?://", stripped) or "call " in stripped or "javascript:" in stripped):
                reasons.append("Mermaid click tới URL/call/javascript không an toàn")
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
            raw_type = _get(block, "type", "")
            block_type = str(getattr(raw_type, "value", raw_type) or "").casefold()
            payload = _get(block, "payload", {}) or {}
            params = _get(block, "params", {}) or {}
            pointer = f"{page_id}#blocks/{index} ({block_id})"
            if block_type == "quiz":
                if payload_status(payload if isinstance(payload, dict) else {}, params if isinstance(params, dict) else {}) == "INVALID":
                    blockers.append(f"invalid_quiz:{pointer}")
            if block_type in ("figure", "interactive", "animation"):
                code = payload.get("code", {}) if isinstance(payload, dict) else {}
                svg = code.get("content", "") if isinstance(code, dict) else ""
                description = str(payload.get("description", ""))
                if block_type == "figure" and payload.get("render_type") == "svg" and (
                    "data-quadratic" in svg or re.search(r"y\s*=\s*-?\d+(?:[.,]\d+)?\s*x(?:²|\^2)",description)):
                    from .parabola_integrity import check_parabola_svg
                    if not check_parabola_svg(svg):
                        blockers.append(f"invalid_quadratic_svg:{pointer}")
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
    obligation_audit = None
    grounding_warnings: list[str] = []
    if manifest:
        from .coverage_plan import audit_obligations, build_coverage_plan

        coverage = coverage_audit(manifest, candidates)
        blockers.extend(f"source_coverage:{b}" for b in coverage["blockers"])
        plan = build_coverage_plan(chapters or [], [manifest])
        for conflict in plan["conflicts"]:
            if conflict["code"] == "MISSING_INSTRUCTION":
                blockers.append(f"obligation:MISSING_INSTRUCTION:{conflict['topic']}")
            elif conflict["code"] == "WRONG_INSTRUCTIONAL_OWNER":
                blockers.append(f"obligation:WRONG_INSTRUCTIONAL_OWNER:{conflict['source_item_id']}")
        system_examples = {ob["source_item_id"] for ob in plan["obligations"]
                           if ob.get("instructional_topic") == "hệ phương trình" and ob["kind"] == "WORKED_EXAMPLE"}
        obligation_audit = audit_obligations(plan, pages or [])
        for row in obligation_audit["rows"]:
            if row["kind"] in {"EXERCISE", "WORKED_EXAMPLE", "FORMULA", "LEARNING_OBJECTIVE"} and row["status"] not in ("EXACT", "EQUIVALENT_VERIFIED"):
                msg = f"obligation:{row['status']}:{row['kind']}-{row['label'] or row['source_item_id']}:{row['reason']}"
                if msg not in blockers:
                    blockers.append(msg)

    # Check quiz grounding & self-containment across all quiz blocks
    from .quiz_grounding import validate_quiz_block_grounding

    src_by_id = {str(it.get("id") or ""): it for it in (manifest or {}).get("items", []) if it.get("id")}
    for page in pages or []:
        page_id = str(_get(page, "id", "") or "")
        for index, block in enumerate(_get(page, "blocks", []) or []):
            raw_t = _get(block, "type", "")
            if str(getattr(raw_t, "value", raw_t) or "").casefold() != "quiz":
                continue
            payload = _get(block, "payload", {}) or {}
            qs = payload.get("questions") if isinstance(payload, dict) else None
            if not isinstance(qs, list):
                continue
            g = validate_quiz_block_grounding(qs, source_items_by_id=src_by_id)
            grounding_warnings.extend(g["warnings"])
            for r in g["question_results"]:
                if not r["valid"]:
                    blockers.append(f"quiz_grounding:{page_id}/{r['question_id']}:{','.join(r['codes'])}")

    ownership = validate_question_ownership(pages or [], chapters or [], manifest=manifest)
    for ov in ownership["violations"]:
        blockers.append(f"ownership:{ov['code']}: {ov['detail']}")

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
        "warnings": list(dict.fromkeys(grounding_warnings)),
        "coverage": ({"covered": coverage["covered"], "required_total": coverage["required_total"],
                      "blocked": coverage["blocked"]} if coverage else None),
        "obligations": ({"covered": obligation_audit["covered"], "required_total": obligation_audit["required_total"],
                         "blocked": obligation_audit["blocked"],
                         "missing_quiz_items": obligation_audit["missing_quiz_items"]} if obligation_audit else None),
        "ownership_violations": len(ownership["violations"]),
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
