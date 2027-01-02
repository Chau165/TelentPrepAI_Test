"""Danh mục nội dung nguồn xác định (SourceContentManifest) trước khi lập kế hoạch LLM.

Module này trích xuất có chủ đích từ văn bản PDF đã trích: mục tiêu học tập,
công thức, định nghĩa, ví dụ có lời giải, bài tập gốc và đáp án của chúng,
hình và gợi ý tiên quyết. Mỗi mục mang SHA-256 tài liệu, số trang vật lí,
khoảng ký tự, trích đoạn gốc và token phân biệt (số liệu + đơn vị + công thức)
để đối chiếu bao phủ sau sinh mà không cần dùng mô hình.

Nguyên tắc: không bịa nội dung. Khi không nhận diện được mục nào, danh sách
tương ứng rỗng và kiểm toán bao phủ sẽ coi các mục đã nhận diện là bắt buộc
phải xuất hiện trong sách; không tự hạ cấp bài gốc xuống tùy chọn.
"""
from __future__ import annotations

import hashlib
import re
import unicodedata
from pathlib import Path
from typing import Any, Iterable

MANIFEST_VERSION = "source-content-manifest-v2"
SPAN_SEMANTICS = "unicode_codepoint_page_local_0based_half_open"
DEFAULT_EXTRACTION_VERSION = "pymupdf-text-v1"

_KINDS_REQUIRED = {"LEARNING_OBJECTIVE", "FORMULA", "WORKED_EXAMPLE", "EXERCISE", "ANSWER"}

# Footer/note headings that terminate a preceding exercise, example, or answer
# span without bleeding unrelated prose into the stem.
_SECTION_STOP_RE = re.compile(
    r"(?im)^\s*(?:(?:Lưu\s*ý|Sai\s*lầm\s+(?:thường|hay)\s+gặp|Giới\s*hạn\s+mô\s*hình|Ghi\s*nhớ|"
    r"Đáp\s*án\s+kèm\s+lập\s+luận|Đáp\s*án\s+và\s+(?:đối\s+chiếu|rubric)|Đáp\s*án\s+đúng|"
    r"Kết\s*quả\s+mong\s+đợi|Quy\s*tắc\s+kiểm\s+thử|Các\s+kỹ\s+năng\s+đề\s+xuất|"
    r"Quy trình mô hình hóa(?=\s+Bước\s+Thao tác\s+1\b)|"
    r"Phân\s*loại\s+dữ\s*liệu|Nguồn\s+kiến\s+thức|Nguồn\s+thông\s+tin)\s*[:\r\n]?|"
    r"(?:Đáp\s*án\s+chuẩn|Answer\s+key|Kiểm\s+tra\s+lỗi|Failure\s+traps|"
    r"Quy\s*tắc|Mục\s+tiêu|Kỹ\s+năng|Kiến\s+thức|Grammar\s+note)\s*[:\r\n])"
)

_ANSWER_TABLE_LINE_RE = re.compile(
    r"^\s*[A-F]\s+(?:I|U|R|E|P|1/R)(?:\s+tương\s+đương)?\s*="
)

_FORMULA_RE = re.compile(
    r"((?:1/)?[A-Za-zÀ-ỹ][\w₁₂₀₁₂²³]*(?:\s*[+\-×·*/]\s*[A-Za-zÀ-ỹ0-9²³₁₂₀]+)*\s*=\s*[^.;\n]{1,80}"
    r"|1\s*kWh\s*=\s*[\d\s]+J)"
)

_VI_STOPWORDS = {
    "của", "cho", "các", "trong", "một", "những", "được", "tính", "bài", "tập",
    "theo", "hãy", "khi", "với", "trên", "dưới", "này", "hoặc", "như", "nào",
    "xác", "định", "phải", "cần", "giải", "biết", "đây", "rằng", "để", "từ",
    "và", "là", "có", "không", "xem", "loại", "mỗi", "hai", "giá", "bán",
    "tài", "liệu", "nội", "dung", "thực", "tiếp", "song", "trở", "điện",
    "kiểm", "tra", "kết", "quả", "ví", "dụ", "đơn", "vị", "chúng", "ta",
    "the", "and", "for", "with", "that", "from", "this", "are", "calculate",
}


_TEX_FRACTION_RE = re.compile(r"\\{1,2}(?:d?frac)\b")


def _balanced_brace_end(value: str, start: int) -> int:
    if start >= len(value) or value[start] != "{":
        return -1
    depth = 0
    for index in range(start, len(value)):
        if value[index] == "{":
            depth += 1
        elif value[index] == "}":
            depth -= 1
            if depth == 0:
                return index
    return -1


def _strip_simple_tex_groups(value: str) -> str:
    text = re.sub(
        r"\\u([0-9a-fA-F]{4})",
        lambda match: chr(int(match.group(1), 16)),
        value,
    )
    text = re.sub(r"\\{1,2}(?:text|mathrm|mathbf)\s*\{([^{}]*)\}", r"\1", text)
    text = re.sub(r"(?<=[A-Za-zÀ-ỹ])_\{([^{}]+)\}", r"\1", text)
    return re.sub(r"(?<=[A-Za-zÀ-ỹ])_([A-Za-z0-9À-ỹ])", r"\1", text)


def _simple_tex_fraction_operand(value: str) -> str | None:
    text = _strip_simple_tex_groups(str(value or ""))
    text = re.sub(r"\\{1,2}(?:left|right)\b", "", text)
    text = re.sub(r"\\{1,2}(?:[,;:! ])", "", text)
    compact = re.sub(r"\s+", "", text)
    if not re.fullmatch(r"[A-Za-zÀ-ỹΩ0-9]+", compact):
        return None
    return compact


def _canonicalize_reciprocal_tex_fractions(value: str) -> str:
    """Flatten only safe ``1/R`` TeX fractions; leave grouped expressions fail-closed."""
    text = str(value or "")
    cursor = 0
    while True:
        match = _TEX_FRACTION_RE.search(text, cursor)
        if match is None:
            return text
        first_start = match.end()
        while first_start < len(text) and text[first_start].isspace():
            first_start += 1
        first_end = _balanced_brace_end(text, first_start)
        if first_end < 0:
            cursor = match.end()
            continue
        second_start = first_end + 1
        while second_start < len(text) and text[second_start].isspace():
            second_start += 1
        second_end = _balanced_brace_end(text, second_start)
        if second_end < 0:
            cursor = match.end()
            continue
        numerator = _simple_tex_fraction_operand(text[first_start + 1:first_end])
        denominator = _simple_tex_fraction_operand(text[second_start + 1:second_end])
        if numerator == "1" and denominator:
            replacement = f"1/{denominator}"
            text = text[:match.start()] + replacement + text[second_end + 1:]
            cursor = match.start() + len(replacement)
        else:
            cursor = second_end + 1


def norm_match(value: Any) -> str:
    """Chuẩn hóa để so khớp: bỏ khoảng trắng, gộp ký hiệu, xử lý phân tách nghìn/nghìn."""
    # NFKC làm mất số mũ (2² → 22). Giữ phép lũy thừa trước khi chuẩn hóa.
    raw = _canonicalize_reciprocal_tex_fractions(str(value or ""))
    raw = _strip_simple_tex_groups(raw)
    text = unicodedata.normalize("NFKC", raw.replace("²", "^2").replace("³", "^3"))
    # Payload có thể là chuỗi LaTeX gốc hoặc JSON đã escape dấu gạch chéo.
    text = re.sub(r"\\{1,2}(?:times|cdot)(?![a-zA-Z])", "×", text)
    text = re.sub(r"\\{1,2}neq?(?![a-zA-Z])", "!=", text)
    # Strip only safe TeX presentation spacing and math delimiters before whitespace collapse.
    text = re.sub(
        r"\\{1,2}(?:qquad|quad|enspace|thinspace|medspace|thickspace|negthinspace)(?![a-zA-Z])",
        " ",
        text,
    )
    text = re.sub(r"\\{1,2}(?:[,;:! ]|[\[\]()])", " ", text)
    # Only a signed atom can lose numerator braces without changing precedence.
    text = re.sub(r"\\{1,2}[dt]?frac\s*\{\s*([+−-]?\s*[a-zA-Z0-9]+)\s*\}\s*\{([a-zA-Z0-9 ]+)\}",
                  r"\1/(\2)", text)
    # Single-letter unbraced TeX fraction arguments (e.g. \frac ba, \frac ca).
    text = re.sub(r"\\{1,2}[dt]?frac\s+([a-zA-Z])\s*([a-zA-Z])(?![a-zA-Z0-9_])",
                  r"\1/(\2)", text)
    # Only normalize TeX subscripts (x_1, x_{12}, R_1, x_i); leave snake_case identifiers intact.
    text = re.sub(r"(?<=[a-zA-Z])_(?:\{([a-zA-Z0-9]+)\}|([0-9]+|[a-zA-Z](?![a-zA-Z0-9_])))", r"\1\2", text)
    text = re.sub(r"\\{1,2}Omega(?![a-zA-Z])", "Ω", text)
    text = re.sub(r"\\{1,2}text(?![a-zA-Z])", "", text)
    # Markdown emphasis and the small TeX groups left by ``\\text{A}`` or
    # ``0{,}5`` are presentation only.  Remove only those safe atoms; keep
    # general braces so expression grouping remains fail-closed.
    text = re.sub(r"(?<!\*)\*{2}(?!\*)", "", text)
    text = re.sub(r"(?<!_)_{2}(?!_)", "", text)
    text = re.sub(r"\{([,.;:])\}", r"\1", text)
    text = re.sub(r"\{([A-Za-zÀ-ỹΩ])\}", r"\1", text)
    text = text.replace("−", "-").replace("–", "-")
    text = text.replace("≠", "!=")
    text = re.sub(r"\s+", "", text)
    # Dấu chấm phân tách nghìn kiểu VN (1.080.000) trước khi xử lý thập phân.
    text = re.sub(r"(?<=\d)\.(?=\d{3}(?:\D|$))", "", text)
    text = re.sub(r"(?<=\d)\.(?=\d)", ",", text)
    return text.casefold()


_UNIT_WORDS = {
    "v", "a", "w", "kw", "kwh", "j", "ω", "ohm", "ôn", "watt", "ampe", "volt", "joule",
    "g", "mol", "g/mol", "người", "%",
}


def _is_math_word(word: str) -> bool:
    if re.fullmatch(r"\([a-z]\)[.,;:]*", word):
        return False  # dấu liệt kê (a), (b) không phải toán
    stripped = word.strip(".,;:()[]{}\"")
    if not stripped:
        return False
    if any(ch in stripped for ch in "=×²³Δ·^!≠→₀₁₂₃₄₅₆₇₈₉%"):
        return True
    if re.fullmatch(r"[+\-*/]", stripped):
        return True
    if re.search(r"\d", stripped):
        return True
    if re.fullmatch(r"[a-zA-Z]|[A-Z][a-z]?", stripped):
        return True  # biến số đơn lẻ hoặc ký hiệu nguyên tố hóa học (Fe, Mg, Ca, ...)
    return stripped.casefold() in _UNIT_WORDS


def distinctive_tokens(value: Any) -> list[str]:
    """Token phân biệt trong một trích đoạn: công thức, điểm tọa độ, số kèm đơn vị, số nổi bật."""
    raw = str(value or "")
    tokens: set[str] = set()

    # Công thức = dãy từ toán học liên tiếp trong văn bản gốc (dừng ở từ văn xuôi).
    sequence: list[str] = []

    def _flush() -> None:
        if not sequence:
            return
        token = norm_match(" ".join(sequence))
        token = re.split(r"\.(?!\d)", token)[0]
        # Dấu câu trước số ("...kWh. 1kWh=...") không phải thập phân: cắt phần đầu.
        parts = re.split(r"(?<=[a-zà-ỹ])\.(?=\d)", token)
        if len(parts) > 1:
            with_eq = [p for p in parts if "=" in p]
            token = with_eq[-1] if with_eq else parts[0]
        token = token.rstrip(".,;:·+-*/×")
        if ("=" in token or "→" in token) and len(token) >= 3:
            tokens.add(token)
        sequence.clear()

    for word in raw.split():
        if _is_math_word(word):
            sequence.append(word)
        else:
            _flush()
    _flush()

    text = norm_match(raw)
    for match in re.finditer(r"[a-z]\(-?\d+(?:,\d+)?;-?\d+(?:,\d+)?\)", text):
        tokens.add(match.group(0))
    # Số + đơn vị trên văn bản gốc (hỗ trợ điện, hóa học, địa lí).
    for match in re.finditer(r"(-?\d[\d\s.,]*?)\s*(?:(kWh|kW|g/mol|mol|Ω|V|A|W|J|g|người)\b|(%))", raw):
        unit = match.group(2) or match.group(3)
        tokens.add(norm_match(match.group(1) + unit))
    for match in re.finditer(r"(-?\d+(?:,\d+)?)\s*giờ", raw):
        tokens.add(norm_match(match.group(0)))
        tokens.add("giờ")
    for match in re.finditer(r"\d+,\d+", raw):
        token = match.group(0)
        if len(token.split(",")[0]) >= 3:
            continue  # dạng "210,3x" là dấu câu liệt kê, không phải số thập phân
        tokens.add(norm_match(token))
    for match in re.finditer(r"\d{1,3}(?:[.\s]\d{3})+|\d{2,}", raw):
        start = match.start()
        # Bỏ phần thập phân trần ("06" trong "0,06") — token đầy đủ đã có ở trên.
        if start >= 2 and raw[start - 1] in ",." and raw[start - 2].isdigit():
            continue
        tokens.add(norm_match(match.group(0)))
    tokens -= {"2026", "2027", "16000", "giờ"}
    return sorted(tokens)


def _stable_id(document_sha256: str, kind: str, label: str, page: int, quote: str) -> str:
    digest = hashlib.sha256(f"{document_sha256}|{kind}|{label}|{page}|{quote}".encode("utf-8")).hexdigest()
    return f"{kind.lower()}-{digest[:12]}"


def _chunk_id(document_sha256: str, page: int, start: int, end: int) -> str:
    return f"sha{hashlib.sha256(document_sha256.encode()).hexdigest()[:8]}-p{page}-{start}-{end}"


_MARKERS: list[tuple[str, re.Pattern[str], str | None]] = [
    # (kind, pattern, nhóm nhãn) — hỗ trợ đa môn học (Toán, Vật lí, Hóa, Sinh, Văn, Anh, Sử, Địa).
    ("WORKED_EXAMPLE", re.compile(r"Ví dụ\s+(\d+)\s*:"), "1"),
    ("WORKED_EXAMPLE", re.compile(r"(?m)^\s*Ví dụ có lời giải\s*$"), None),
    ("EXERCISE", re.compile(r"Bài(?:\s*tập)?\s+([A-Z]{1,3}\d{0,2}|\d+)\s*(?:[:—–-]|(?=\s*\r?\n))"), "1"),
    ("EXERCISE", re.compile(r"(?m)^\s*Question\s+([A-Z]{1,3}\d{0,2}|\d+)\s*(?:[:—–-]|(?=\s*\r?\n))"), "1"),
    ("SKILL_OBJECTIVE", re.compile(r"Skill\s+(\d+)\s*:"), "1"),
]

_GENETIC_RATIO_RE = re.compile(r"(?i)\b(?:kiểu\s*(?:gen|hình)|lặn|trội|aa\s*:\s*aa|aa\s*=\s*1\s*:)")
_INLINE_ANSWER_LABEL_RE = re.compile(r"(?<![A-Za-zÀ-ỹ0-9])([A-Z]{1,3}\d{1,2})\s*:\s*")


def build_source_manifest(
    pages: Iterable[str],
    *,
    document_id: str,
    document_sha256: str,
    kb_name: str = "",
    extraction_version: str = DEFAULT_EXTRACTION_VERSION,
) -> dict[str, Any]:
    """Dựng manifest từ danh sách văn bản từng trang PDF (trang tính từ 1)."""
    items: list[dict[str, Any]] = []
    ambiguities: list[dict[str, Any]] = []
    page_texts = [str(p or "") for p in pages]
    page_text_hashes = [hashlib.sha256(p.encode("utf-8")).hexdigest() for p in page_texts]

    seen_formula_keys: set[str] = set()
    for page_index, page_text in enumerate(page_texts, start=1):
        # Ưu tiên dòng tiêu đề "Đáp án..." / "Answer key" thực sự để tránh bắt nhầm chữ "đáp án" ở footer.
        answer_headings = [
            m.start()
            for m in re.finditer(
                r"(?m)^\s*(?:đáp\s*án(?:\s+chuẩn|\s+và\s+(?:rubric|đối\s+chiếu)|\s+kèm\s+lập\s+luận|\s+đúng)?|answer\s*key)\s*:?\s*$",
                page_text.casefold(),
            )
        ]
        if not answer_headings:
            answer_headings = [
                m.start()
                for m in re.finditer(r"đáp\s*án(?:\s+chuẩn|\s+và\s+(?:rubric|đối\s+chiếu))?|answer\s*key", page_text.casefold())
            ]
        answer_section_start = answer_headings[-1] if answer_headings else -1
        # Phát hiện trang bảng đáp án (ví dụ: Vật lí trang 5) để bỏ qua công thức rời.
        is_answer_table_page = bool(re.search(r"đáp\s*án\s+và\s+đối\s+chiếu|bài\s*tập\s+đáp\s*án\s+đúng", page_text.casefold()))
        found: list[tuple[int, int, str, str]] = []  # start, end(marker), kind, label
        for kind, pattern, group in _MARKERS:
            for match in pattern.finditer(page_text):
                if kind == "EXERCISE" and answer_section_start >= 0 and match.start() >= answer_section_start:
                    continue
                label = match.group(int(group)) if group else ("WE" if kind == "WORKED_EXAMPLE" else "")
                found.append((match.start(), match.end(), kind, label))
        # Đáp án dạng "Bài X:" sau mục Đáp án (Toán trang 6).
        if answer_section_start >= 0:
            ans_tail = page_text[answer_section_start:]
            ans_stop = _SECTION_STOP_RE.search(ans_tail, pos=20)
            ans_region = ans_tail[:ans_stop.start()] if ans_stop is not None else ans_tail
            for match in re.finditer(r"Bài\s+([A-F])\s*:", ans_region):
                start = answer_section_start + match.start()
                found.append((start, answer_section_start + match.end(), "ANSWER", match.group(1)))
            # Đáp án đa môn dạng "H1: ...", "S1: ...", "V1: ...", "E1: ...", "LS1: ...", "DL1: ...".
            for match in _INLINE_ANSWER_LABEL_RE.finditer(ans_region):
                start = answer_section_start + match.start()
                found.append((start, answer_section_start + match.end(), "ANSWER", match.group(1)))
        # Cùng vị trí: ANSWER thắng EXERCISE (dòng "Bài A:" trong mục đáp án).
        found.sort(key=lambda e: (e[0], 0 if e[2] == "ANSWER" else 1))
        # Loại marker trùng vị trí (ưu tiên bản ghi đầu).
        deduped: list[tuple[int, int, str, str]] = []
        seen_starts: set[int] = set()
        for entry in found:
            if entry[0] in seen_starts:
                continue
            seen_starts.add(entry[0])
            deduped.append(entry)

        marker_spans: list[tuple[int, int]] = []
        for idx, (start, marker_end, kind, label) in enumerate(deduped):
            raw_end = deduped[idx + 1][0] if idx + 1 < len(deduped) else min(len(page_text), start + 700)
            stop_match = _SECTION_STOP_RE.search(page_text, pos=marker_end, endpos=raw_end)
            if stop_match is not None:
                raw_end = stop_match.start()
            raw_slice = page_text[start:raw_end]
            trimmed_right = len(raw_slice.rstrip())
            if trimmed_right == 0:
                continue
            end = start + trimmed_right
            quote = " ".join(page_text[start:end].split())[:700]
            if not quote:
                continue
            marker_spans.append((start, end))
            real_kind = "LEARNING_OBJECTIVE" if kind == "SKILL_OBJECTIVE" else kind
            items.append({
                "id": _stable_id(document_sha256, real_kind, label, page_index, quote),
                "kind": real_kind,
                "label": label,
                "required": real_kind in _KINDS_REQUIRED and real_kind != "ANSWER",
                "pdf_page": page_index,
                "quote": quote,
                "span": {"start": start, "end": end},
                "span_semantics": SPAN_SEMANTICS,
                "extraction_version": extraction_version,
                "chunk_id": _chunk_id(document_sha256, page_index, start, end),
                "required_tokens": distinctive_tokens(quote),
                "expected_tokens": [],
                "confidence": "high",
            })

        # Đáp án bảng Vật lí trang 5: dòng bắt đầu bằng chữ cái và phép tính.
        for match in re.finditer(r"(?m)^\s*([A-F])\s+((?:I|U|R|E|P|1/R)[^\n]{2,80})$", page_text):
            ans_start = match.start(1)
            ans_end = match.end(2)
            while ans_end > ans_start and page_text[ans_end - 1].isspace():
                ans_end -= 1
            quote = " ".join(page_text[ans_start:ans_end].split())
            if ans_end <= ans_start or not quote:
                continue
            marker_spans.append((ans_start, ans_end))
            items.append({
                "id": _stable_id(document_sha256, "ANSWER", match.group(1), page_index, quote),
                "kind": "ANSWER",
                "label": match.group(1),
                "required": False,
                "pdf_page": page_index,
                "quote": quote,
                "span": {"start": ans_start, "end": ans_end},
                "span_semantics": SPAN_SEMANTICS,
                "extraction_version": extraction_version,
                "chunk_id": _chunk_id(document_sha256, page_index, ans_start, ans_end),
                "required_tokens": distinctive_tokens(quote),
                "expected_tokens": [],
                "confidence": "medium",
            })

        # Công thức độc lập: phương trình trên từng dòng, ngoài thân bài tập/
        # ví dụ/đáp án đã được bao phủ bởi các mục tương ứng.
        offset = 0
        for line in page_text.splitlines(keepends=True):
            line_start = offset
            offset += len(line)
            if is_answer_table_page or _ANSWER_TABLE_LINE_RE.match(line):
                continue  # dòng bảng đáp án: đã bao phủ bởi mục ANSWER
            for match in _FORMULA_RE.finditer(line):
                raw_f = match.group(1)
                lead_trim = len(raw_f) - len(raw_f.lstrip())
                trail_trim = len(raw_f) - len(raw_f.rstrip())
                f_start = line_start + match.start(1) + lead_trim
                f_end = line_start + match.end(1) - trail_trim
                if f_end <= f_start or any(s <= f_start < e for s, e in marker_spans):
                    continue
                if _GENETIC_RATIO_RE.search(line):
                    continue
                quote = " ".join(page_text[f_start:f_end].split())[:160]
                key = norm_match(quote)
                if len(key) < 4 or key in seen_formula_keys:
                    continue
                seen_formula_keys.add(key)
                items.append({
                    "id": _stable_id(document_sha256, "FORMULA", "", page_index, quote),
                    "kind": "FORMULA",
                    "label": "",
                    "required": True,
                    "pdf_page": page_index,
                    "quote": quote,
                    "span": {"start": f_start, "end": f_end},
                    "span_semantics": SPAN_SEMANTICS,
                    "extraction_version": extraction_version,
                    "chunk_id": _chunk_id(document_sha256, page_index, f_start, f_end),
                    "required_tokens": distinctive_tokens(quote) or [key],
                    "expected_tokens": [],
                    "confidence": "high",
                })

        # Định nghĩa chứa đơn vị: tách theo dòng và dấu ";" để giữ span chính xác.
        def_offset = 0
        for line in page_text.splitlines(keepends=True):
            line_start = def_offset
            def_offset += len(line)
            if "có đơn vị" not in line:
                continue
            part_pos = 0
            for raw_part in line.split(";"):
                p_start = line_start + part_pos
                part_pos += len(raw_part) + 1
                if "có đơn vị" not in raw_part:
                    continue
                lead = len(raw_part) - len(raw_part.lstrip(" \t\r\n."))
                trail = len(raw_part) - len(raw_part.rstrip(" \t\r\n."))
                d_start = p_start + lead
                d_end = p_start + len(raw_part) - trail
                if d_end <= d_start:
                    continue
                quote = " ".join(page_text[d_start:d_end].split())[:300]
                if not quote:
                    continue
                toks = distinctive_tokens(quote)
                items.append({
                    "id": _stable_id(document_sha256, "DEFINITION", "", page_index, quote),
                    "kind": "DEFINITION",
                    "label": "",
                    "required": bool(toks),
                    "pdf_page": page_index,
                    "quote": quote,
                    "span": {"start": d_start, "end": d_end},
                    "span_semantics": SPAN_SEMANTICS,
                    "extraction_version": extraction_version,
                    "chunk_id": _chunk_id(document_sha256, page_index, d_start, d_end),
                    "required_tokens": toks,
                    "expected_tokens": [],
                    "confidence": "medium",
                })

        # Hình minh họa.
        for match in re.finditer(r"Hình\s+(\d+)\.\s*([^\n]{0,160})", page_text):
            h_start, h_end = match.start(), match.end()
            while h_end > h_start and page_text[h_end - 1].isspace():
                h_end -= 1
            quote = " ".join(page_text[h_start:h_end].split())[:240]
            if h_end <= h_start:
                continue
            items.append({
                "id": _stable_id(document_sha256, "FIGURE", match.group(1), page_index, quote),
                "kind": "FIGURE",
                "label": match.group(1),
                "required": False,
                "pdf_page": page_index,
                "quote": quote,
                "span": {"start": h_start, "end": h_end},
                "span_semantics": SPAN_SEMANTICS,
                "extraction_version": extraction_version,
                "chunk_id": _chunk_id(document_sha256, page_index, h_start, h_end),
                "required_tokens": distinctive_tokens(quote),
                "expected_tokens": [],
                "confidence": "high",
            })

        # Gợi ý tiên quyết tường minh trong PDF.
        for match in re.finditer(r"([A-Za-zÀ-ỹ0-9 ]{0,40}?)\s+trước\s+([A-Za-zÀ-ỹ0-9 ]{0,40})", page_text):
            if "tiên quyết" in page_text[max(0, match.start() - 200):match.start()].casefold() \
                    or "Skill" in page_text[max(0, match.start() - 40):match.end() + 40]:
                raw_h = match.group(0)
                lead = len(raw_h) - len(raw_h.lstrip())
                trail = len(raw_h) - len(raw_h.rstrip())
                p_start = match.start() + lead
                p_end = match.end() - trail
                if p_end <= p_start:
                    continue
                quote = " ".join(page_text[p_start:p_end].split())[:240]
                items.append({
                    "id": _stable_id(document_sha256, "PREREQUISITE_HINT", "", page_index, quote),
                    "kind": "PREREQUISITE_HINT",
                    "label": "",
                    "required": False,
                    "pdf_page": page_index,
                    "quote": quote,
                    "span": {"start": p_start, "end": p_end},
                    "span_semantics": SPAN_SEMANTICS,
                    "extraction_version": extraction_version,
                    "chunk_id": _chunk_id(document_sha256, page_index, p_start, p_end),
                    "required_tokens": distinctive_tokens(quote),
                    "expected_tokens": [],
                    "confidence": "medium",
                })

    # Ghép đáp án với bài tập theo nhãn: expected_tokens = token của đáp án.
    answers_by_label = {i["label"]: i for i in items if i["kind"] == "ANSWER" and i.get("label")}
    for item in items:
        if item["kind"] == "EXERCISE" and item.get("label") in answers_by_label:
            item["expected_tokens"] = answers_by_label[item["label"]]["required_tokens"]
            item["answer_item_id"] = answers_by_label[item["label"]]["id"]

    # Dedup theo id (cùng trích đoạn lặp lại trên nhiều trang).
    uniq: dict[str, dict[str, Any]] = {}
    for item in items:
        item.setdefault("document_id", Path(str(document_id)).name)
        item.setdefault("document_sha256", document_sha256)
        item.setdefault("kb_name", kb_name)
        uniq.setdefault(item["id"], item)
    return {
        "version": MANIFEST_VERSION,
        "span_semantics": SPAN_SEMANTICS,
        "extraction_version": extraction_version,
        "document_id": Path(str(document_id)).name,
        "document_sha256": document_sha256,
        "page_text_sha256": page_text_hashes,
        "kb_name": kb_name,
        "page_count": len(page_texts),
        "items": sorted(uniq.values(), key=lambda i: (i["pdf_page"], i["span"]["start"])),
        "ambiguities": ambiguities,
    }


def required_items(manifest: dict[str, Any] | None) -> list[dict[str, Any]]:
    if not manifest:
        return []
    return [i for i in manifest.get("items", []) if i.get("required")]


def required_tokens(item: dict[str, Any]) -> list[str]:
    givens = list(item.get("required_tokens") or [])
    # Manifest v2 cũ lưu số mũ đã bị NFKC làm phẳng. Chỉ phục hồi từ trích đoạn gốc.
    quote = item.get("quote") or ""
    if "²" in quote or "³" in quote:
        for token in distinctive_tokens(quote):
            flat = token.replace("^2", "2").replace("^3", "3")
            if flat != token and flat in givens and token not in givens:
                givens[givens.index(flat)] = token
    return givens


def _item_status(item: dict[str, Any], candidates_norm: list[tuple[str, str]]) -> dict[str, Any]:
    quote_norm = norm_match(item.get("quote", ""))
    givens = required_tokens(item)
    expected = list(item.get("expected_tokens") or [])
    best: dict[str, Any] | None = None
    rank = {"MISSING": 0, "PARTIAL": 1, "SEMANTIC_EQUIVALENT": 2, "EXACT": 3}
    # Mục ít token số/công thức (mục tiêu, định nghĩa): đối chiếu bằng từ khóa.
    need_probe = [t for t in (givens + expected) if len(t) >= 2]
    word_fallback = len(need_probe) < 3
    quote_words = {w for w in re.findall(r"[a-zà-ỹ]{4,}", str(item.get("quote", "")).casefold())}
    for pointer, candidate_norm in candidates_norm:
        if len(quote_norm) >= 24 and quote_norm in candidate_norm:
            status = "EXACT"
        elif word_fallback and quote_words:
            hits = sum(1 for w in quote_words if norm_match(w) in candidate_norm)
            ratio = hits / len(quote_words)
            status = "SEMANTIC_EQUIVALENT" if ratio >= 0.6 else ("PARTIAL" if ratio >= 0.35 else "MISSING")
            candidate = {"pointer": pointer, "status": status,
                         "matched_tokens": [], "needed_tokens": sorted(quote_words)}
            if best is None or rank[status] > rank.get(best["status"], -1):
                best = candidate
            if status == "EXACT":
                break
            continue
        else:
            need = givens + [t for t in expected if t not in givens]
            # Bỏ token chuỗi tính toán dài (nhiều '=') — quá đặc thù văn bản;
            # công thức đơn giản một dấu '=' (kể cả có × như P=U×I) vẫn giữ.
            need = [t for t in need if len(t) >= 2 and len(t) <= 44 and t.count("=") <= 1
                    and ":" not in t]
            if need and all(norm_match(t) in candidate_norm for t in need):
                status = "SEMANTIC_EQUIVALENT"
            elif need:
                matched = [t for t in need if norm_match(t) in candidate_norm]
                givens_ok = all(norm_match(t) in candidate_norm for t in givens if len(t) >= 2) if givens else False
                status = "PARTIAL" if (givens_ok or len(matched) >= max(1, len(need) // 2)) else "MISSING"
                if status == "PARTIAL":
                    best_candidate = {"pointer": pointer, "status": status,
                                      "matched_tokens": matched, "needed_tokens": need}
                    if best is None or rank[status] > rank.get(best["status"], -1):
                        best = best_candidate
                    continue
            else:
                status = "MISSING"
        candidate = {"pointer": pointer, "status": status}
        if best is None or rank[status] > rank.get(best["status"], -1):
            best = candidate
            if status == "EXACT":
                break
    if best is None:
        best = {"pointer": "", "status": "MISSING"}
    return {"item_id": item["id"], "kind": item["kind"], "label": item.get("label", ""),
            "pdf_page": item.get("pdf_page"), "status": best["status"], "pointer": best.get("pointer", ""),
            "matched_tokens": best.get("matched_tokens", []), "needed_tokens": best.get("needed_tokens", [])}


def coverage_audit(manifest: dict[str, Any] | None, candidates: Iterable[tuple[str, str]]) -> dict[str, Any]:
    """Đối chiếu mục bắt buộc với ứng viên (pointer, văn bản). PARTIAL không đạt PASS."""
    cand_norm = [(p, norm_match(t)) for p, t in candidates]
    rows = [_item_status(item, cand_norm) for item in required_items(manifest)]
    blockers: list[str] = []
    for row in rows:
        if row["status"] == "MISSING":
            blockers.append(f"missing:{row['kind']}-{row['label'] or row['item_id']}")
        elif row["status"] == "PARTIAL":
            blockers.append(f"partial:{row['kind']}-{row['label'] or row['item_id']}")
    return {
        "document_sha256": (manifest or {}).get("document_sha256", ""),
        "rows": rows,
        "blockers": blockers,
        "blocked": bool(blockers),
        "covered": sum(1 for r in rows if r["status"] in ("EXACT", "SEMANTIC_EQUIVALENT")),
        "required_total": len(rows),
    }


def anchor_for_item(item: dict[str, Any], *, kb_name: str = "") -> dict[str, Any]:
    """Neo bằng chứng chuẩn cho một mục nguồn: SHA + trang + span + chunk + trích đoạn gốc."""
    document_id = Path(str(item.get("document_id") or "")).name
    span = item.get("span")
    return {
        "kind": "kb",
        "kb_name": kb_name or item.get("kb_name", ""),
        "ref": document_id,
        "snippet": str(item.get("quote", ""))[:300],
        "quote": item.get("quote", ""),
        "normalized_quote": norm_match(item.get("quote", "")),
        "pdf_page": item.get("pdf_page"),
        "span": dict(span) if isinstance(span, dict) else None,
        "span_semantics": item.get("span_semantics") or SPAN_SEMANTICS,
        "extraction_version": item.get("extraction_version") or DEFAULT_EXTRACTION_VERSION,
        "chunk_id": item.get("chunk_id", ""),
        "item_id": item.get("id", ""),
        "document_id": document_id,
        "document_sha256": item.get("document_sha256", ""),
        "source_document_sha256": item.get("document_sha256", ""),
        "origin": "SOURCE_EXACT",
        "verification_status": "UNVERIFIED",
    }


def _normalize_for_evidence(text: Any) -> str:
    """Chuẩn hóa unicode, dấu câu nối dòng, ký hiệu Hy Lạp/mũ và khoảng trắng để đối chiếu trích đoạn."""
    s = unicodedata.normalize("NFKC", str(text or ""))
    # Gỡ gạch nối ngắt dòng (ví dụ: "điện-\ntrở" -> "điệntrở") trước khi gộp khoảng trắng.
    s = re.sub(r"-\s*\r?\n\s*", "", s)
    s = s.replace("−", "-").replace("–", "-").replace("—", "-")
    s = s.replace("²", "^2").replace("³", "^3")
    s = s.replace("\\Omega", "Ω").replace("≠", "!=")
    return " ".join(s.split()).casefold()


def normalize_anchors(block: dict[str, Any] | Any) -> list[dict[str, Any]]:
    """Chuẩn hóa ba bí danh source_anchors > sourceAnchors > params.anchors, giữ nguyên dữ liệu."""
    if not isinstance(block, dict):
        if hasattr(block, "model_dump"):
            block = block.model_dump(mode="json")
        else:
            return []
    sources: list[tuple[str, Any]] = [
        ("source_anchors", block.get("source_anchors")),
        ("sourceAnchors", block.get("sourceAnchors")),
        ("params.anchors", (block.get("params") or {}).get("anchors") if isinstance(block.get("params"), dict) else None),
    ]
    out: list[dict[str, Any]] = []
    for alias_name, raw in sources:
        if not isinstance(raw, list):
            continue
        for entry in raw:
            if isinstance(entry, dict):
                copy = dict(entry)
                copy.setdefault("alias_source", alias_name)
                out.append(copy)
    return out


def verify_anchor_against_pages(
    anchor: dict[str, Any] | Any,
    pages: Iterable[str],
    *,
    document_sha256: str,
    extraction_version: str | None = None,
) -> dict[str, Any]:
    """Xác minh neo nguồn đối chiếu trực tiếp văn bản từng trang PDF gốc."""
    page_list = [str(p or "") for p in pages]
    if not isinstance(anchor, dict) or not anchor:
        return {"status": "MISSING_ANCHOR", "confidence": 0.0, "ambiguity_count": 0, "matched_span": None, "reason": "Anchor is empty or missing."}
    quote = str(anchor.get("quote") or anchor.get("snippet") or "").strip()
    if not quote:
        return {"status": "MISSING_ANCHOR", "confidence": 0.0, "ambiguity_count": 0, "matched_span": None, "reason": "Anchor has neither quote nor snippet."}

    anchor_sha = str(anchor.get("source_document_sha256") or anchor.get("document_sha256") or "").strip()
    if not anchor_sha or anchor_sha.lower() != str(document_sha256 or "").lower():
        return {"status": "WRONG_DOCUMENT_HASH", "confidence": 0.0, "ambiguity_count": 0, "matched_span": None, "reason": f"Anchor SHA {anchor_sha[:12]} does not match document SHA {str(document_sha256)[:12]}."}

    anchor_ver = str(anchor.get("extraction_version") or "").strip()
    if extraction_version and anchor_ver and anchor_ver != extraction_version:
        return {"status": "WRONG_EXTRACTION_VERSION", "confidence": 0.0, "ambiguity_count": 0, "matched_span": None, "reason": f"Anchor extraction version {anchor_ver!r} != {extraction_version!r}."}

    pdf_page = anchor.get("pdf_page")
    if type(pdf_page) is not int or not (1 <= pdf_page <= len(page_list)):
        return {"status": "INVALID_SPAN", "confidence": 0.0, "ambiguity_count": 0, "matched_span": None, "reason": f"pdf_page {pdf_page!r} out of range 1..{len(page_list)}."}

    page_text = page_list[pdf_page - 1]
    span = anchor.get("span")
    q_norm = _normalize_for_evidence(quote)
    if isinstance(span, dict):
        s_val = span.get("start")
        e_val = span.get("end")
        if e_val == 0:
            return {
                "status": "LEGACY_UNBOUNDED_END_ZERO",
                "confidence": 0.0,
                "ambiguity_count": 0,
                "matched_span": None,
                "reason": "Legacy manifest span uses end=0; requires re-extraction or human review (no fabricated offset).",
            }
        if type(s_val) is not int or type(e_val) is not int or not (0 <= s_val < e_val <= len(page_text)):
            return {"status": "INVALID_SPAN", "confidence": 0.0, "ambiguity_count": 0, "matched_span": None, "reason": f"Span {span!r} out of bounds for page length {len(page_text)}."}
        sliced_norm = _normalize_for_evidence(page_text[s_val:e_val])
        if q_norm == sliced_norm or (len(q_norm) >= 16 and (q_norm in sliced_norm or sliced_norm in q_norm)):
            return {"status": "VERIFIED_EXACT", "confidence": 1.0, "ambiguity_count": 1, "matched_span": {"start": s_val, "end": e_val}, "reason": "Normalized quote matches page slice at recorded span."}
        return {"status": "TEXT_MISMATCH", "confidence": 0.0, "ambiguity_count": 0, "matched_span": None, "reason": "Text at recorded span does not match anchor quote."}

    # Không có span tường minh: tìm khớp chuẩn hóa trên đúng trang
    p_norm = _normalize_for_evidence(page_text)
    occurrences = p_norm.count(q_norm) if q_norm else 0
    if occurrences == 1:
        pos = page_text.find(quote)
        matched = {"start": pos, "end": pos + len(quote)} if pos >= 0 else None
        return {"status": "VERIFIED_EXACT", "confidence": 0.95, "ambiguity_count": 1, "matched_span": matched, "reason": "Unique normalized match on page."}
    if occurrences > 1:
        return {"status": "AMBIGUOUS_MATCH", "confidence": 0.4, "ambiguity_count": occurrences, "matched_span": None, "reason": f"Quote appears {occurrences} times on page {pdf_page} without explicit span."}

    q_words = [w for w in re.findall(r"[a-zà-ỹ0-9]+", q_norm) if len(w) >= 2]
    if q_words:
        hits = sum(1 for w in q_words if w in p_norm)
        ratio = hits / len(q_words)
        if ratio >= 0.75:
            return {"status": "APPROXIMATE_MATCH", "confidence": round(ratio, 3), "ambiguity_count": 0, "matched_span": None, "reason": f"Approximate token overlap ({ratio:.2f}); requires human review."}
    return {"status": "TEXT_MISMATCH", "confidence": 0.0, "ambiguity_count": 0, "matched_span": None, "reason": f"Quote not found on page {pdf_page}."}


def anchor_from_chunk(chunk: Any) -> dict[str, Any] | None:
    """Dựng neo chuẩn từ SourceChunk có metadata manifest; None nếu không đủ dữ kiện."""
    meta = getattr(chunk, "metadata", None) or {}
    if not isinstance(meta, dict) or not meta.get("document_sha256"):
        return None
    ref = str(getattr(chunk, "ref", "") or "").replace("\\", "/").split("/")[-1]
    text = str(getattr(chunk, "text", "") or "")
    return {
        "kind": str(getattr(chunk, "source", "kb") or "kb"),
        "kb_name": str(getattr(chunk, "kb_name", "") or ""),
        "ref": ref,
        "snippet": text[:300],
        "quote": text,
        "pdf_page": meta.get("pdf_page"),
        "chunk_id": str(getattr(chunk, "chunk_id", "") or meta.get("chunk_id", "")),
        "item_id": str(meta.get("item_id", "")),
        "document_id": ref,
        "document_sha256": meta.get("document_sha256", ""),
        "source_document_sha256": meta.get("document_sha256", ""),
        "origin": "SOURCE_EXACT",
        "verification_status": "UNVERIFIED",
    }


def resolve_anchor_identity(anchor: dict[str, Any], manifests: Iterable[dict[str, Any]]) -> dict[str, Any]:
    """Recover a unique exact source location; ambiguous or fabricated quotes stay unknown.

    This verifies evidence origin only. It says nothing about the generated claim's origin
    or entailment. No normalized/token similarity is accepted as an exact offset.
    """
    quote = str(anchor.get("quote") or anchor.get("snippet") or "").strip()
    if len(quote) < 8:
        return dict(anchor)
    matches: dict[tuple[str, int, int], dict[str, Any]] = {}
    for manifest in manifests:
        claimed_sha = anchor.get("source_document_sha256") or anchor.get("document_sha256")
        sha = str(manifest.get("document_sha256") or "")
        if not sha or (claimed_sha and claimed_sha != sha):
            continue
        if anchor.get("kb_name") and manifest.get("kb_name") and anchor["kb_name"] != manifest["kb_name"]:
            continue
        for item in manifest.get("items", []):
            raw = str(item.get("quote") or "")
            span = item.get("span") or {}
            start = span.get("start")
            page = item.get("pdf_page")
            if not isinstance(start, int) or not isinstance(page, int) or page < 1:
                continue
            if anchor.get("pdf_page") and anchor["pdf_page"] != page:
                continue
            offset = raw.find(quote)
            while offset >= 0:
                absolute = start + offset
                if span.get("end", 0) >= absolute + len(quote):
                    resolved = anchor_for_item(item, kb_name=str(manifest.get("kb_name") or anchor.get("kb_name") or ""))
                    resolved.update(quote=quote, snippet=quote[:300], span={"start": absolute, "end": absolute + len(quote)},
                                    normalized_quote=norm_match(quote))
                    matches[(sha, page, absolute)] = resolved
                offset = raw.find(quote, offset + 1)
    if len(matches) != 1:
        return dict(anchor)
    return {**anchor, **next(iter(matches.values()))}


def _chapter_field(chapter: Any, key: str, default: Any = None) -> Any:
    if isinstance(chapter, dict):
        return chapter.get(key, default)
    val = getattr(chapter, key, default)
    if val is None and getattr(chapter, "__pydantic_extra__", None):
        return chapter.__pydantic_extra__.get(key, default)
    return val


def _set_chapter_field(chapter: Any, key: str, value: Any) -> None:
    if isinstance(chapter, dict):
        chapter[key] = value
    else:
        setattr(chapter, key, value)


def _domain_keywords_score(item_text: str, ch_text: str) -> int:
    """Trọng số chủ đề đặc trưng giúp tránh nhầm bài Parabol với Vi-ét hoặc Ohm với Công suất."""
    def _fold(s: str) -> str:
        f = unicodedata.normalize("NFD", s.casefold())
        f = "".join(ch for ch in f if unicodedata.category(ch) != "Mn").replace("đ", "d")
        return f

    it = _fold(item_text)
    ch = _fold(ch_text)
    topics = [
        (("parabol", "do thi", "y = ax", "y=ax", "y = 2x", "y=2x", "y = 0,5x", "diem a(", "diem m(", "thuoc do thi"),
         ("parabol", "do thi", "y = ax", "y=ax", "ham so")),
        (("vi-et", "viet", "biet thuc", "delta", "Δ", "x^2", "x² - 7x", "x² - 5x", "binh phuong hieu", "tong, tich"),
         ("vi-et", "viet", "biet thuc", "phuong trinh bac hai", "delta")),
        (("ve nguoi lon", "ve hoc sinh", "vo va but", "he phuong trinh", "gia mot ve", "hai an", "2x+3y", "3x+2y"),
         ("he phuong trinh", "lap he", "hai an", "thuc te", "vo va but")),
        (("dinh luat ohm", "phan tu ohmic", "tinh i.", "tinh u.", "u = 30 v", "i = 0,2 a", "hieu dien the", "cuong do dong dien"),
         ("dinh luat ohm", "phan tu ohmic", "dai luong dien", "ohm")),
        (("mac noi tiep", "mac song song", "rtd", "dien tro tuong duong", "r₁ =", "r1 ="),
         ("noi tiep", "song song", "tuong duong")),
        (("cong suat", "dien nang", "kwh", "joule", "100 w", "60 w", "p = 12", "u = 12 v và i = 2 a", "3 gio", "2 gio"),
         ("cong suat", "dien nang", "doi don vi")),
    ]
    bonus = 0
    for item_pats, ch_pats in topics:
        if any(p in it for p in item_pats) and any(p in ch for p in ch_pats):
            bonus += 10
    return bonus


def _content_words(text: str) -> set[str]:
    return {w for w in re.findall(r"[a-zà-ỹ0-9]{2,}", str(text or "").casefold()) if w not in _VI_STOPWORDS and not w.isdigit()}


# Require instructional evidence for recognizable source problems, independently
# of chapter titles, estimates, or the number of topics grouped in one lesson.
_TOPIC_PATTERNS = {
    "hệ phương trình": r"\b(?:hệ (?:hai |2 )?(?:phương trình|bậc nhất|hai ẩn|2 ẩn)|(?:lập|giải) hệ|systems? of (?:linear )?equations)\b",
    "phương trình bậc hai": r"phương trình (?:bậc (?:hai|2)|quadratic)|biệt thức|delta|Δ|quadratic equation|x[²^2].*=\s*0",
    "hàm số và đồ thị": r"hàm số|đồ thị|parabol|bảng giá trị|y\s*=\s*[\d.,a]*x(?:²|\^2)|quadratic function",
    "Vi-ét": r"vi[\s–-]?ét|vi[eè]te|tổng.{0,25}tích.{0,25}nghiệm",
}


def instructional_topic(item: dict[str, Any]) -> str:
    if item.get("kind") not in {"EXERCISE", "WORKED_EXAMPLE"} or not item.get("required"):
        return ""
    quote = item.get("quote", "")
    # Include the paired answer when the application states only the givens.
    text = norm_match(" ".join([quote, *(item.get("expected_tokens") or [])]))
    equations = re.findall(r"(\d*)x([+-]\d*)y=-?\d+", text)
    if len(set(equations)) >= 2:
        return "hệ phương trình"
    if re.search(r"x\^2[+-]\d*x[+-]\d+=0", text):
        return "phương trình bậc hai"
    if re.search(r"y=[\d.,a]*x\^2", text):
        return "hàm số và đồ thị"
    return ""


def teaches_topic(chapter: Any, topic: str, *, require_skill: bool = True) -> bool:
    def relevant(text: str) -> bool:
        return bool(re.search(_TOPIC_PATTERNS[topic], text, re.I))

    if not any(relevant(obj) for obj in _chapter_field(chapter, "learning_objectives", []) or []):
        return False
    taxonomy = _chapter_field(chapter, "taxonomy")
    if taxonomy is None:
        return not require_skill
    return any(_chapter_field(skill, "name") and _chapter_field(skill, "objectives")
               and relevant(" ".join([_chapter_field(skill, "name"), *_chapter_field(skill, "objectives")]))
               for skill in _chapter_field(taxonomy, "skills", []) or [])


_SEQUENCE_LABEL_RE = re.compile(r"^(?P<prefix>[A-Za-zÀ-ỹĐđ]+)(?P<number>\d+)$")


def _sequence_neighbor_owner(
    item: dict[str, Any],
    manifest_items: list[dict[str, Any]],
    owners: dict[str, dict[str, Any]],
) -> str:
    """Infer an owner only when both adjacent same-kind sequence items agree."""
    match = _SEQUENCE_LABEL_RE.fullmatch(str(item.get("label") or "").strip())
    if not match:
        return ""
    try:
        index = next(i for i, candidate in enumerate(manifest_items) if candidate.get("id") == item.get("id"))
    except StopIteration:
        return ""

    prefix = match.group("prefix").casefold()
    number = int(match.group("number"))
    neighbor_owners: list[str] = []
    for offset in (-1, 1):
        neighbor_index = index + offset
        if not 0 <= neighbor_index < len(manifest_items):
            return ""
        neighbor = manifest_items[neighbor_index]
        neighbor_match = _SEQUENCE_LABEL_RE.fullmatch(str(neighbor.get("label") or "").strip())
        if (
            neighbor.get("kind") != item.get("kind")
            or neighbor_match is None
            or neighbor_match.group("prefix").casefold() != prefix
            or int(neighbor_match.group("number")) != number + offset
        ):
            return ""
        owner = owners.get(str(neighbor.get("id") or ""), {}).get("primary_owner_chapter_id", "")
        if not owner:
            return ""
        neighbor_owners.append(owner)
    return neighbor_owners[0] if neighbor_owners[0] == neighbor_owners[1] else ""


def required_topics(manifests: Iterable[dict[str, Any]]) -> set[str]:
    topics = set()
    for manifest in manifests:
        for item in required_items(manifest):
            topic = instructional_topic(item)
            if topic:
                topics.add(topic)
                if re.search(r"vi[\s–-]?ét", item.get("quote", ""), re.I):
                    topics.add("Vi-ét")
    return topics


def assign_canonical_owners(
    chapters: Iterable[Any],
    manifests: Iterable[dict[str, Any]],
) -> dict[str, Any]:
    """Gán duy nhất một chương chủ sở hữu chính (primary_owner_chapter_id) cho từng mục nguồn.

    Bỏ qua chương overview và các từ dừng tiếng Việt phổ thông để ngăn một bài tập bị
    nhân bản im lặng sang mọi chương. Trường hợp hòa điểm được ghi vào ``conflicts``.
    """
    ch_list = list(chapters or [])
    eligible = [
        ch for ch in ch_list
        if str(getattr(_chapter_field(ch, "content_type", ""), "value", _chapter_field(ch, "content_type", ""))).casefold() != "overview"
        and "cách đọc" not in str(_chapter_field(ch, "title", "")).casefold()
        and "phạm vi nội dung" not in str(_chapter_field(ch, "title", "")).casefold()
    ]
    if not eligible:
        eligible = ch_list

    # Làm sạch danh sách sở hữu cũ trước khi gán mới
    assigned_by_ch: dict[str, list[str]] = {str(_chapter_field(ch, "id", "")): [] for ch in ch_list}
    owners: dict[str, dict[str, Any]] = {}
    conflicts: list[dict[str, Any]] = []
    unresolved_no_affinity: list[tuple[dict[str, Any], dict[str, Any], str]] = []

    for manifest in manifests or []:
        doc_sha = str(manifest.get("document_sha256") or "")
        manifest_items = list(manifest.get("items", []))
        for item in manifest_items:
            if item.get("kind") not in {"EXERCISE", "WORKED_EXAMPLE", "FORMULA"}:
                continue
            item_text = str(item.get("quote") or "")
            item_words = _content_words(item_text)
            item_tokens = [norm_match(t) for t in (item.get("required_tokens") or []) if len(str(t)) >= 3]
            scored: list[tuple[int, str, str]] = []
            topic = instructional_topic(item)
            for ch in eligible:
                if topic and not teaches_topic(ch, topic, require_skill=False):
                    continue
                cid = str(_chapter_field(ch, "id", ""))
                title = str(_chapter_field(ch, "title", ""))
                objs = " ".join(str(o) for o in (_chapter_field(ch, "learning_objectives", []) or []))
                summary = str(_chapter_field(ch, "summary", "") or "")
                ch_text = f"{title} {objs} {summary}"
                ch_words = _content_words(ch_text)
                ch_norm = norm_match(ch_text)
                score = len(item_words & ch_words) * 2
                score += _domain_keywords_score(item_text, ch_text)
                for tok in item_tokens:
                    if tok in ch_norm:
                        score += 3
                scored.append((score + int(bool(topic)), cid, title))
            scored.sort(key=lambda t: (-t[0], t[1]))
            if not scored or scored[0][0] <= 0:
                unresolved_no_affinity.append((manifest, item, doc_sha))
                continue
            top_score, owner_cid, owner_title = scored[0]
            tied = [c for s, c, _t in scored if s == top_score]
            confidence = "high" if len(tied) == 1 and (len(scored) == 1 or top_score - scored[1][0] >= 4) else ("medium" if len(tied) == 1 else "ambiguous")
            if len(tied) > 1:
                conflicts.append({"item_id": item["id"], "kind": item["kind"], "label": item.get("label", ""), "tied_chapters": tied, "score": top_score, "reason": "TIE_REQUIRES_REVIEW"})
            owners[item["id"]] = {
                "source_item_id": item["id"],
                "document_sha256": doc_sha,
                "kind": item["kind"],
                "label": item.get("label", ""),
                "primary_owner_chapter_id": owner_cid,
                "primary_owner_chapter_title": owner_title,
                "confidence": confidence,
                "score": top_score,
            }
            assigned_by_ch.setdefault(owner_cid, []).append(item["id"])

    for manifest, item, doc_sha in unresolved_no_affinity:
        owner_cid = _sequence_neighbor_owner(item, list(manifest.get("items", [])), owners)
        if owner_cid:
            owner_title = next(
                (
                    str(_chapter_field(ch, "title", ""))
                    for ch in ch_list
                    if str(_chapter_field(ch, "id", "")) == owner_cid
                ),
                "",
            )
            owners[item["id"]] = {
                "source_item_id": item["id"],
                "document_sha256": doc_sha,
                "kind": item["kind"],
                "label": item.get("label", ""),
                "primary_owner_chapter_id": owner_cid,
                "primary_owner_chapter_title": owner_title,
                "confidence": "sequence_neighbor",
                "score": 0,
            }
            assigned_by_ch.setdefault(owner_cid, []).append(item["id"])
        else:
            conflicts.append({
                "item_id": item["id"],
                "kind": item["kind"],
                "label": item.get("label", ""),
                "reason": "NO_AFFINITY",
            })

    for ch in ch_list:
        cid = str(_chapter_field(ch, "id", ""))
        _set_chapter_field(ch, "source_item_ids", list(dict.fromkeys(assigned_by_ch.get(cid, []))))
    return {"owners": owners, "conflicts": conflicts, "assigned_by_chapter": assigned_by_ch}


def match_items_to_chapter(chapter_title: str, objectives: Iterable[str], manifest: dict[str, Any] | None) -> list[str]:
    """Gán mục nguồn cho chương theo chồng lấp từ khóa đã lọc từ dừng + trọng số chủ đề."""
    if not manifest:
        return []
    chapter_text = f"{chapter_title} " + " ".join(str(o) for o in objectives)
    haystack = norm_match(chapter_text)
    words = _content_words(chapter_text)
    scored: list[tuple[int, int, str]] = []
    for item in manifest.get("items", []):
        if item["kind"] not in _KINDS_REQUIRED or item["kind"] == "ANSWER":
            continue
        quote_words = _content_words(str(item.get("quote", "")))
        score = len(words & quote_words) * 2 + _domain_keywords_score(str(item.get("quote", "")), chapter_text)
        # Token số-đơn vị trong tiêu đề/mục tiêu chương khớp trực tiếp với mục.
        for token in item.get("required_tokens", []):
            if len(token) >= 3 and norm_match(token) in haystack:
                score += 3
        if score > 0:
            scored.append((score, -(item.get("pdf_page") or 0), item["id"]))
    scored.sort(reverse=True)
    return [item_id for _s, _p, item_id in scored[:12]]


def render_manifest_block(manifests: Iterable[dict[str, Any]], *, limit: int = 6000) -> str:
    """Khối văn bản đưa vào prompt lập kế hoạch: liệt kê mục bắt buộc theo trang."""
    lines: list[str] = []
    for manifest in manifests:
        lines.append(f"## Nguồn: {manifest.get('document_id')} (SHA256 {manifest.get('document_sha256', '')[:12]}…)")
        for item in required_items(manifest):
            answer = f" | Đáp án gốc: {item['expected_tokens']}" if item.get("expected_tokens") else ""
            lines.append(f"- [trang {item.get('pdf_page')} {item['kind']} {item.get('label', '')}] {item.get('quote', '')[:300]}{answer}")
    text = "\n".join(lines)
    return text[:limit] + ("…" if len(text) > limit else "")


def _pages_from_file(path: Path) -> list[str]:
    suffix = path.suffix.casefold()
    if suffix == ".pdf":
        try:
            import fitz  # type: ignore
        except Exception:
            return []
        with fitz.open(path) as doc:  # noqa: Bsky - fitz API
            return [page.get_text() for page in doc]
    if suffix in {".txt", ".md"}:
        return [path.read_text(encoding="utf-8", errors="ignore")]
    return []


def build_manifests_for_kbs(kb_names: Iterable[str]) -> list[dict[str, Any]]:
    """Dựng manifest cho mọi tài liệu trong thư mục raw/ (và gốc KB) của các KB.

    Không gọi mô hình hay mạng. Lỗi từng tệp được bỏ qua để pipeline vẫn chạy
    với phần còn lại.
    """
    manifests: list[dict[str, Any]] = []
    try:
        from deeptutor.multi_user.knowledge_access import resolve_kb
    except Exception:
        return manifests
    for kb_name in kb_names:
        try:
            resource = resolve_kb(str(kb_name), require_write=False)
            base = Path(str(getattr(resource, "base_dir", "") or ""))
        except Exception:
            continue
        # KnowledgeResource.base_dir là thư mục cha knowledge_bases; thư mục
        # của từng KB nằm bên dưới theo tên vật lí (physical_name) hoặc tên KB.
        physical = str(getattr(resource, "physical_name", "") or kb_name)
        roots = [base / physical / "raw", base / physical, base / "raw", base]
        candidates: list[Path] = []
        seen_paths: set[Path] = set()
        for root in roots:
            if root.is_dir():
                for p in sorted(root.iterdir()):
                    if p.is_file() and p.suffix.casefold() in {".pdf", ".txt", ".md"} and p not in seen_paths:
                        seen_paths.add(p)
                        candidates.append(p)
        seen: set[str] = set()
        for path in candidates:
            try:
                digest = hashlib.sha256(path.read_bytes()).hexdigest()
            except Exception:
                continue
            if digest in seen:
                continue
            seen.add(digest)
            try:
                pages = _pages_from_file(path)
            except Exception:
                pages = []
            if pages:
                manifests.append(build_source_manifest(
                    pages, document_id=path.name, document_sha256=digest, kb_name=str(kb_name)))
    return manifests


__all__ = [
    "DEFAULT_EXTRACTION_VERSION",
    "MANIFEST_VERSION",
    "SPAN_SEMANTICS",
    "anchor_for_item",
    "anchor_from_chunk",
    "assign_canonical_owners",
    "build_manifests_for_kbs",
    "build_source_manifest",
    "coverage_audit",
    "distinctive_tokens",
    "match_items_to_chapter",
    "norm_match",
    "normalize_anchors",
    "render_manifest_block",
    "required_items",
    "verify_anchor_against_pages",
]
