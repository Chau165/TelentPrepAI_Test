"""Source-grounded, self-contained quiz validation (P0-B).

Validates SOURCE_EXACT, SOURCE_ADAPTED, and AI_ADDED questions independently of
LLM self-assessment. Catches:
- dangling references ("dữ kiện trên", "theo bảng trên", "the data above") without stimulus
- self-reported unsolvable items ("không cung cấp", "chưa thể lập và giải")
- generic placeholder answers/templates ("gồm a vé", "a, b, m, n")
- leaked notes/instructions ("Lưu ý:", "Sai lầm thường gặp:", "Kết quả mong đợi khi kiểm thử")
- deterministic linear-system elimination sign errors (e.g. adding positive multiples
  when coefficients share the same sign, or subtracting when opposite signs)
- invalid option keys, duplicate option texts, and block-level answer-letter bias
"""
from __future__ import annotations

from collections import Counter
import re
from typing import Any, Iterable

GROUNDING_VALIDATOR_VERSION = "quiz-grounding-v1"

_DANGLING_REF_RE = re.compile(
    r"(?i)\b(?:dữ\s+kiện\s+(?:ở\s+)?trên|bảng\s+(?:ở\s+)?trên|hình\s+(?:ở\s+)?trên|"
    r"đoạn\s+(?:trích|văn)\s+(?:ở\s+)?trên|ở\s+bài\s+[a-f]\b|theo\s+bài\s+[a-f]\b|"
    r"the\s+data\s+above|as\s+shown\s+above|table\s+above|figure\s+above|passage\s+above)"
)

_UNSOLVABLE_RE = re.compile(
    r"(?i)(?:không\s+cung\s+cấp\s+(?:hai|đủ|dữ\s+kiện|mức\s+giá|số\s+liệu)|"
    r"chưa\s+thể\s+(?:lập|giải)|phần\s+trích\s+dẫn\s+không|"
    r"không\s+có\s+đáp\s+án\s+nguồn|missing\s+given|insufficient\s+information)"
)

_GENERIC_PLACEHOLDER_RE = re.compile(
    r"(?i)(?:nếu\s+nhóm\s+.*\bgồm\s+a\b.*\bb\b.*tổng\s+tiền\s+là\s+m|"
    r"giả\s+sử\s+.*\blà\s+a\s*,\s*b\s*,\s*c\s*,\s*d\b|"
    r"\bax\s*\+\s*by\s*=\s*m\b.*\bcx\s*\+\s*dy\s*=\s*n\b)"
)

_LEAKED_NOTE_RE = re.compile(
    r"(?i)(?:lưu\s+ý\s*:|sai\s+lầm\s+(?:thường|hay)\s+gặp\s*:|giới\s+hạn\s+mô\s+hình\s*:|"
    r"kết\s+quả\s+mong\s+đợi\s+khi\s+kiểm\s+thử|quy\s+tắc\s+kiểm\s+thử\s*:)"
)

_FOREIGN_SCRIPT_RE = re.compile(
    r"[\u0400-\u04FF\u0600-\u06FF\u0900-\u097F\u0980-\u09FF\u0A80-\u0AFF\u0E00-\u0E7F\u4E00-\u9FFF\uAC00-\uD7AF]+"
)

_DANGLING_EXPLANATION_ARTIFACT_RE = re.compile(r"\.\s+[a-z]=[a-z]\s*$")

_EQ_2VAR_RE = re.compile(
    r"([+-]?\s*\d*)\s*x\s*([+-]\s*\d*)\s*y\s*=\s*([+-]?\s*\d+)",
    re.I,
)


def _parse_coeff(raw: str) -> int:
    s = re.sub(r"\s+", "", str(raw or ""))
    if s in ("", "+"):
        return 1
    if s == "-":
        return -1
    return int(s)


def _check_elimination_sign_error(prompt: str) -> dict[str, Any] | None:
    """Detect impossible positive-multiplier elimination instructions on 2x2 linear systems."""
    p = str(prompt or "")
    low = p.casefold()
    if "khử" not in low and "eliminate" not in low:
        return None
    asks_pos = bool(re.search(r"số\s+nguyên\s+dương|positive\s+(?:integer|multiple)", low))
    if not asks_pos:
        return None
    asks_add = bool(re.search(r"\bcộng\s+hai\s+phương\s+trình|\badd(?:ing)?\s+the\s+two\s+equations", low))
    asks_sub = bool(re.search(r"\btrừ\s+hai\s+phương\s+trình|\bsubtract(?:ing)?\s+the\s+two\s+equations", low))
    if not (asks_add ^ asks_sub):
        return None

    m_var = re.search(r"khử\s*\\?\(?([xy])\\?\)?|eliminate\s+([xy])", low)
    if not m_var:
        return None
    target_var = (m_var.group(1) or m_var.group(2) or "").lower()

    eqs = _EQ_2VAR_RE.findall(p)
    if len(eqs) < 2:
        return None
    a1, b1, _c1 = _parse_coeff(eqs[0][0]), _parse_coeff(eqs[0][1]), _parse_coeff(eqs[0][2])
    a2, b2, _c2 = _parse_coeff(eqs[1][0]), _parse_coeff(eqs[1][1]), _parse_coeff(eqs[1][2])
    c1, c2 = (a1, a2) if target_var == "x" else (b1, b2)
    if c1 == 0 or c2 == 0:
        return None
    same_sign = (c1 > 0) == (c2 > 0)
    if asks_add and same_sign:
        return {
            "code": "ELIMINATION_SIGN_ERROR",
            "detail": (
                f"Hệ có hệ số của {target_var} cùng dấu ({c1} và {c2}); "
                "nhân số nguyên dương rồi CỘNG không thể khử biến (phải TRỪ)."
            ),
        }
    if asks_sub and not same_sign:
        return {
            "code": "ELIMINATION_SIGN_ERROR",
            "detail": (
                f"Hệ có hệ số của {target_var} trái dấu ({c1} và {c2}); "
                "nhân số nguyên dương rồi TRỪ không thể khử biến (phải CỘNG)."
            ),
        }
    return None


def validate_quiz_question_grounding(
    question: dict[str, Any],
    *,
    source_item: dict[str, Any] | None = None,
    answer_item: dict[str, Any] | None = None,
    language: str = "vi",
) -> dict[str, Any]:
    """Validate one quiz question for self-containment, options, and deterministic math traps."""
    stem = str(question.get("question") or "").strip()
    ans = str(question.get("correct_answer") or "").strip()
    expl = str(question.get("explanation") or "").strip()
    qtype = str(question.get("question_type") or "").strip().casefold()
    options = question.get("options") if isinstance(question.get("options"), dict) else {}
    has_stimulus = bool(str(question.get("stimulus") or "").strip())
    prov = question.get("provenance") if isinstance(question.get("provenance"), dict) else {}
    origin = str(prov.get("origin") or ("SOURCE_EXACT" if question.get("source_item_ids") else "AI_ADDED")).upper()

    codes: list[str] = []
    details: list[str] = []

    def _add(code: str, msg: str) -> None:
        if code not in codes:
            codes.append(code)
        details.append(msg)

    if not stem:
        _add("EMPTY_QUESTION", "Câu hỏi rỗng.")
    if not ans:
        _add("EMPTY_ANSWER", "Thiếu đáp án chuẩn.")
    if qtype == "fill_in_blank" and ans and re.search(
        r"_{2,}\s*[;,.]\s*(?:kết quả(?: này)?|đáp án)\s+(?:là|bằng)\s*\$?"
        + re.escape(ans.strip("$")) + r"\$?\s*[.!]?\s*$", stem, re.I
    ):
        _add("ANSWER_IN_STEM", "Đề điền khuyết đã ghi sẵn đáp án ngay sau chỗ trống.")

    if _UNSOLVABLE_RE.search(stem) or _UNSOLVABLE_RE.search(ans) or _UNSOLVABLE_RE.search(expl):
        _add("SELF_REPORTED_UNSOLVABLE", "Câu hỏi hoặc đáp án tự khai báo thiếu dữ kiện / chưa thể giải.")

    if _GENERIC_PLACEHOLDER_RE.search(ans) or _GENERIC_PLACEHOLDER_RE.search(stem):
        _add("GENERIC_PLACEHOLDER_ANSWER", "Câu hỏi hoặc đáp án dùng biến tổng quát giả định (a, b, m, n) thay vì dữ kiện cụ thể.")

    if not has_stimulus and origin != "SOURCE_EXACT" and _DANGLING_REF_RE.search(stem):
        # Allow if the stem itself includes numeric equations/givens sufficient to solve.
        has_numbers = len(re.findall(r"\d+(?:[.,]\d+)?", stem)) >= 2
        if not has_numbers or re.search(r"(?i)ở\s+bài\s+[a-f]\b|theo\s+bài\s+[a-f]\b|phần\s+trích\s+dẫn", stem):
            _add("UNATTACHED_REFERENCE", "Câu hỏi tham chiếu tới dữ kiện ngoài ('trên', 'bài C', ...) nhưng không đính kèm stimulus đầy đủ.")
        if re.search(r"(?i)bài\s+[a-f]\b", stem) and not has_numbers:
            _add("MISSING_GIVENS", "Câu hỏi tham chiếu bài nguồn nhưng không nêu dữ kiện số.")

    if _LEAKED_NOTE_RE.search(stem):
        _add("LEAKED_SOURCE_NOTE", "Đề bài chứa ghi chú/chỉ dẫn nguồn không thuộc đề.")

    if str(language or "vi").casefold().startswith(("vi", "en")):
        for field_name, field_val in (("câu hỏi", stem), ("đáp án", ans), ("lời giải", expl)):
            foreign = _FOREIGN_SCRIPT_RE.search(field_val)
            if foreign:
                _add("FOREIGN_SCRIPT_ARTIFACT", f"Phát hiện ký tự ngoài ngôn ngữ bài học ({foreign.group(0)!r}) trong {field_name}.")
                break
        if _DANGLING_EXPLANATION_ARTIFACT_RE.search(expl):
            _add("DANGLING_EXPLANATION_ARTIFACT", "Phần lời giải chứa đoạn gán rời rạc thừa ở cuối câu.")

    # Option validation for choice / multiple_choice
    if qtype in {"choice", "single_choice", "multiple_choice"}:
        if len(options) < 2:
            _add("INSUFFICIENT_OPTIONS", "Câu trắc nghiệm cần tối thiểu 2 lựa chọn.")
        else:
            norm_texts: dict[str, str] = {}
            for k, v in options.items():
                vt = " ".join(str(v or "").casefold().split())
                if not vt:
                    _add("EMPTY_OPTION", f"Lựa chọn {k!r} bị rỗng.")
                elif vt in norm_texts:
                    _add("DUPLICATE_OPTION_TEXT", f"Lựa chọn {k!r} trùng nội dung với {norm_texts[vt]!r}.")
                else:
                    norm_texts[vt] = str(k)
            valid_keys = {str(k).strip().casefold() for k in options.keys()}
            if qtype == "multiple_choice":
                chosen = [x.strip().casefold() for x in re.split(r"[,;\s]+", ans) if x.strip()]
                if not chosen or any(c not in valid_keys for c in chosen):
                    _add("INVALID_OPTION_KEY", f"Đáp án {ans!r} không khớp tập khóa lựa chọn {sorted(options.keys())}.")
            else:
                if ans.strip().casefold() not in valid_keys:
                    _add("INVALID_OPTION_KEY", f"Đáp án {ans!r} không thuộc các khóa {sorted(options.keys())}.")

    # Deterministic elimination check
    elim_err = _check_elimination_sign_error(stem)
    if elim_err:
        _add(elim_err["code"], elim_err["detail"])

    # If a source item is bound, verify required givens weren't silently stripped
    if source_item and origin in {"SOURCE_EXACT", "SOURCE_ADAPTED"}:
        combined = f"{stem} {ans} {expl}".casefold()
        for num in re.findall(r"\d+(?:[.,]\d+)?", str(source_item.get("quote") or "")):
            if len(num) >= 2 and num.casefold() not in combined and num.replace(",", ".").casefold() not in combined:
                _add("MISSING_GIVENS", f"Thiếu dữ kiện số {num!r} từ mục nguồn {source_item.get('id')}.")
                break

    return {
        "validator_version": GROUNDING_VALIDATOR_VERSION,
        "question_id": str(question.get("question_id") or ""),
        "origin": origin,
        "valid": not codes,
        "codes": codes,
        "details": details,
        "status": "VALID" if not codes else ("INCORRECT" if "ELIMINATION_SIGN_ERROR" in codes or "INVALID_OPTION_KEY" in codes else "UNDERSPECIFIED"),
    }


def validate_quiz_block_grounding(
    questions: Iterable[dict[str, Any]],
    *,
    source_items_by_id: dict[str, dict[str, Any]] | None = None,
    language: str = "vi",
) -> dict[str, Any]:
    """Validate every question in a quiz block and report option-letter distribution bias."""
    q_list = list(questions or [])
    results: list[dict[str, Any]] = []
    letter_counts: Counter[str] = Counter()
    for q in q_list:
        sids = q.get("source_item_ids") or ([q["source_item_id"]] if q.get("source_item_id") else [])
        src_item = (source_items_by_id or {}).get(str(sids[0])) if sids else None
        r = validate_quiz_question_grounding(q, source_item=src_item, language=language)
        results.append(r)
        if str(q.get("question_type") or "").casefold() in {"choice", "single_choice"}:
            key = str(q.get("correct_answer") or "").strip().upper()
            if key:
                letter_counts[key] += 1

    warnings: list[str] = []
    total_choice = sum(letter_counts.values())
    if total_choice >= 4 and len(letter_counts) == 1:
        warnings.append("ANSWER_LETTER_BIAS")
    return {
        "validator_version": GROUNDING_VALIDATOR_VERSION,
        "valid": all(r["valid"] for r in results),
        "question_results": results,
        "option_distribution": dict(letter_counts),
        "warnings": warnings,
    }


__all__ = [
    "GROUNDING_VALIDATOR_VERSION",
    "validate_quiz_block_grounding",
    "validate_quiz_question_grounding",
]
