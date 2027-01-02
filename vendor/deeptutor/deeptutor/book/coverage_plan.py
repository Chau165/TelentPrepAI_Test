"""Source Coverage Plan (P0-A) — durable, versioned obligation ledger before page generation.

Separates lesson exposition obligations from student-assessable quiz obligations,
parses atomic subparts, enforces one canonical owner per EXERCISE, and compares
actual generated blocks against every obligation without trusting LLM claims.
"""
from __future__ import annotations

import ast
from fractions import Fraction
import hashlib
import json
import re
from typing import Any, Iterable

from .source_manifest import distinctive_tokens, norm_match, required_tokens, instructional_topic, required_topics, teaches_topic

COVERAGE_PLAN_VERSION = "source-coverage-plan-v1"

_SUBPART_SPLIT_RE = re.compile(r"(?=\(\s*[a-d]\s*\))")
_SENTENCE_SPLIT_RE = re.compile(r"(?<=[.!?])\s+(?=[A-ZÀ-ỸĐ])")
_FIG_LABEL_END_RE = re.compile(r"(?:^|\s)(?:Hình|Figure)\s+\d+\.$", re.I)
_FIG_CAPTION_START_RE = re.compile(
    r"^(?:(?:Hình|Figure)\s+\d+[.:]\s*)?(?:Đồ\s+thị|Hình(?:\s+(?:vẽ|ảnh|minh\s*h[oọ]a))?|Biểu\s+đồ|Sơ\s+đồ|Figure|Diagram|Graph|Illustration)\b",
    re.I,
)
_PROVENANCE_DISCLOSURE_RE = re.compile(
    r"(?:tự\s+(?:vẽ|dựng|phác\s*h[oọ]a|biên\s+soạn)|được\s+(?:tự\s+)?(?:vẽ|dựng|phác\s*h[oọ]a|tạo)\s+từ|"
    r"không\s+phải\s+(?:hình|ảnh)\s+chụp|đề\s+thi\s+chính\s+thức|nguồn\s*:|chú\s+thích\s+nguồn|"
    r"self[- ]?drawn|not\s+(?:a\s+)?(?:photo|screenshot|scan)|official\s+exam|source\s*:|courtesy\s+of|adapted\s+from)",
    re.I,
)
_NON_CAPTION_START_RE = re.compile(
    r"^(?:\(\s*[a-z]\s*\)|ví\s+dụ|bài|bước|giải|giải\s+thích|chứng\s+minh|ta\s+có|"
    r"kiểm\s+tra|kết\s+luận|suy\s+ra|vậy|đặt|gọi|hệ\s+thức|lưu\s+ý|chú\s+ý|nhận\s+xét|sai\s+lầm|quy\s+tắc)\b",
    re.I,
)
_EXTRA_MATH_RE = re.compile(
    r"[=<>≠≤≥±×÷·^²³√Δ]|(?<!\d)\d+(?:[.,]\d+)?\s*(?:Ω|V|A|W|kW|kWh|J|g|mol|%|m|cm|km|s|h|giờ|đồng)\b",
    re.I,
)
_UNSUPPORTED_TEX_MACRO_RE = re.compile(
    r"\\(?:[dt]?frac|left|right|mathrm|mathbf|operatorname|sqrt|pm|div|overline|underline)\b"
)


def _is_figure_provenance_caption(sentence: str, prev_sentence: str = "") -> bool:
    """True only for non-instructional figure attribution/provenance disclosures without math content."""
    s = " ".join(str(sentence or "").split()).strip()
    if not s or _NON_CAPTION_START_RE.match(s):
        return False
    body = re.sub(r"^(?:Hình|Figure)\s+\d+[.:]\s*", "", s, flags=re.I)
    if not body or _NON_CAPTION_START_RE.match(body):
        return False
    if distinctive_tokens(body) or _EXTRA_MATH_RE.search(body):
        return False
    if not _PROVENANCE_DISCLOSURE_RE.search(body):
        return False
    return bool(_FIG_CAPTION_START_RE.match(s) or _FIG_LABEL_END_RE.search(str(prev_sentence or "").strip()))


def _split_subparts_with_provenance(quote: str, kind: str) -> tuple[list[str], list[str]]:
    """Split an item into mandatory instructional subparts and non-instructional figure provenance captions."""
    raw = " ".join(str(quote or "").split())
    if not raw:
        return [], []
    if kind == "EXERCISE":
        # Check explicit (a), (b), (c)... subparts first
        if re.search(r"\(\s*a\s*\)", raw) and re.search(r"\(\s*b\s*\)", raw):
            parts = [p.strip() for p in _SUBPART_SPLIT_RE.split(raw) if p.strip()]
            return (parts if len(parts) >= 2 else [raw]), []
        # Check multi-output prompt: "Tính X và Y"
        m = re.search(r"(Tính\s+[^.;?!]+\s+và\s+[^.;?!]+)", raw, re.I)
        if m:
            return [raw, m.group(1).strip()], []
        return [raw], []
    if kind == "WORKED_EXAMPLE":
        # Existing v2 manifests may end mid-row of the following process table.
        # Keep the original span and tokens; the table header isn't a worked assertion.
        raw = re.split(r"(?<=[.!?])\s+Quy trình mô hình hóa\s+Bước\s+Thao tác\s+1\b", raw, maxsplit=1)[0]
        # Split distinct worked assertions (e.g. "Điểm M(2;2) ... Điểm N(2;3) ...")
        sents = [s.strip() for s in _SENTENCE_SPLIT_RE.split(raw) if s.strip()]
        if len(sents) < 2:
            return [raw], []
        mandatory: list[str] = []
        captions: list[str] = []
        for idx, sent in enumerate(sents):
            prev = sents[idx - 1] if idx > 0 else ""
            if _is_figure_provenance_caption(sent, prev):
                captions.append(sent)
            else:
                mandatory.append(sent)
        if not mandatory:
            return [raw], []
        return mandatory, captions
    return [raw], []


def _chapter_field(ch: Any, name: str, default: Any = None) -> Any:
    if isinstance(ch, dict):
        return ch.get(name, default)
    val = getattr(ch, name, None)
    if val is None:
        extra = getattr(ch, "__pydantic_extra__", None) or {}
        val = extra.get(name, default)
    return default if val is None else val


def parse_atomic_subparts(quote: str, kind: str) -> list[str]:
    """Split a multi-part exercise or worked example into atomic verifiable clauses."""
    mandatory, _captions = _split_subparts_with_provenance(quote, kind)
    return mandatory


def _pair_answer_item(item: dict[str, Any], manifest: dict[str, Any]) -> dict[str, Any] | None:
    label = str(item.get("label") or "").strip()
    if not label:
        return None
    for cand in manifest.get("items") or []:
        if cand.get("kind") == "ANSWER" and str(cand.get("label") or "").strip() == label:
            if not cand.get("document_sha256") or cand.get("document_sha256") == item.get("document_sha256"):
                return cand
    return None


def _build_item_index(chapters: Iterable[Any]) -> dict[str, list[str]]:
    owners: dict[str, list[str]] = {}
    for ch in chapters or []:
        cid = str(_chapter_field(ch, "id", "") or "")
        for sid in _chapter_field(ch, "source_item_ids", []) or []:
            s = str(sid)
            if cid and s not in owners:
                owners[s] = [cid]
            elif cid and cid not in owners[s]:
                owners[s].append(cid)
    return owners


def _extract_givens(item: dict[str, Any]) -> list[str]:
    quote = str(item.get("quote") or "")
    givens: list[str] = []
    # Capture numeric equations / values with units or variable assignments
    for m in re.finditer(
        r"(?:[A-Za-zÀ-ỹ][A-Za-z0-9₁₂₀²³]*\s*=\s*-?\d+(?:[.,]\d+)?(?:\s*(?:Ω|V|A|W|kW|kWh|J|h|s|đ|đồng))?"
        r"|-?\d+(?:[.,]\d+)?\s*(?:Ω|V|A|W|kW|kWh|J|giờ|h|s|nghìn đồng|đồng|vé))",
        quote,
    ):
        g = " ".join(m.group(0).split())
        if g not in givens:
            givens.append(g)
    return givens


def _required_outputs(item: dict[str, Any], answer_item: dict[str, Any] | None) -> list[str]:
    out: list[str] = []
    if answer_item:
        out.extend(distinctive_tokens(answer_item.get("quote") or ""))
    if not out:
        out.extend(item.get("expected_tokens") or [])
    return list(dict.fromkeys(str(t) for t in out if t))


def _obligation_id(book_id: str, item_id: str, ob_type: str) -> str:
    digest = hashlib.sha256(f"{book_id}|{item_id}|{ob_type}".encode("utf-8")).hexdigest()[:12]
    return f"ob-{digest}"


def build_coverage_plan(
    chapters: Iterable[Any],
    manifests: Iterable[dict[str, Any]],
    *,
    book_id: str = "",
    taxonomy_mappings: dict[str, Any] | None = None,
) -> dict[str, Any]:
    """Create a deterministic versioned Source Coverage Plan before page generation."""
    manifests = list(manifests or [])
    ch_list = list(chapters or [])
    ch_by_id = {str(_chapter_field(c, "id", "")): c for c in ch_list}
    item_owners = _build_item_index(ch_list)
    map_by_item = {
        str(m.get("source_item_id")): m
        for m in (taxonomy_mappings or {}).get("mappings") or []
        if m.get("source_item_id")
    }

    obligations: list[dict[str, Any]] = []
    conflicts: list[dict[str, Any]] = []
    for topic in sorted(required_topics(manifests)):
        if not any(teaches_topic(ch, topic) for ch in ch_list):
            conflicts.append({"code": "MISSING_INSTRUCTION", "topic": topic})
    seen_item_ids: set[str] = set()

    for manifest in manifests or []:
        doc_sha = str(manifest.get("document_sha256") or "")
        doc_id = str(manifest.get("document_id") or "")
        for item in manifest.get("items") or []:
            kind = str(item.get("kind") or "")
            if kind not in {"EXERCISE", "WORKED_EXAMPLE", "FORMULA", "DEFINITION", "LEARNING_OBJECTIVE"}:
                continue
            item_id = str(item.get("id") or "")
            if not item_id or item_id in seen_item_ids:
                continue
            seen_item_ids.add(item_id)
            owners = item_owners.get(item_id) or []
            owner_cid = owners[0] if owners else ""
            topic = instructional_topic(item)
            if topic and not teaches_topic(ch_by_id.get(owner_cid, {}), topic):
                conflicts.append({"code": "WRONG_INSTRUCTIONAL_OWNER", "source_item_id": item_id})
            if len(owners) > 1:
                conflicts.append({
                    "code": "MULTIPLE_OWNERS",
                    "source_item_id": item_id,
                    "owners": owners,
                })
            elif not owner_cid and kind in {"EXERCISE", "WORKED_EXAMPLE"}:
                conflicts.append({
                    "code": "UNASSIGNED_REQUIRED_ITEM",
                    "source_item_id": item_id,
                    "kind": kind,
                    "label": item.get("label", ""),
                })

            answer_item = _pair_answer_item(item, manifest) if kind == "EXERCISE" else None
            subparts, provenance_subparts = _split_subparts_with_provenance(str(item.get("quote") or ""), kind)
            quiz_req = kind == "EXERCISE"
            expo_req = True
            tmap = map_by_item.get(item_id) or {}
            skill_candidates = list(tmap.get("approved_skill_ids") or tmap.get("suggested_skill_ids") or [])
            mapping_status = str(tmap.get("provenance") or "UNMAPPED")
            planned_page_ids = list(_chapter_field(ch_by_id.get(owner_cid, {}), "page_ids", []) or [])
            planned_page_id = str(planned_page_ids[0]) if planned_page_ids else ""

            base = {
                "source_item_id": item_id,
                "document_id": doc_id,
                "document_sha256": doc_sha,
                "pdf_page": item.get("pdf_page"),
                "span": item.get("span"),
                "kind": kind,
                "label": str(item.get("label") or ""),
                "quote": str(item.get("quote") or ""),
                "subparts": subparts,
                **({"provenance_subparts": provenance_subparts} if provenance_subparts else {}),
                "givens": _extract_givens(item),
                "requested_outputs": _required_outputs(item, answer_item),
                "required_tokens": required_tokens(item),
                "answer_item_id": str((answer_item or {}).get("id") or ""),
                "answer_quote": str((answer_item or {}).get("quote") or ""),
                "owner_chapter_id": owner_cid,
                "planned_page_id": planned_page_id,
                **({"instructional_topic": topic} if topic else {}),
                "skill_candidates": skill_candidates,
                "skill_mapping_status": mapping_status,
                "required": bool(item.get("required", kind != "DEFINITION")),
            }

            if expo_req:
                obligations.append({
                    **base,
                    "obligation_id": _obligation_id(book_id, item_id, "exposition"),
                    "obligation_type": "exposition",
                    "planned_block_type": "section",
                    "exposition_required": True,
                    "quiz_required": quiz_req,
                })
            if quiz_req:
                obligations.append({
                    **base,
                    "obligation_id": _obligation_id(book_id, item_id, "quiz"),
                    "obligation_type": "quiz",
                    "planned_block_type": "quiz",
                    "exposition_required": False,
                    "quiz_required": True,
                })

    plan_digest = hashlib.sha256(
        json.dumps(obligations, ensure_ascii=False, sort_keys=True).encode("utf-8")
    ).hexdigest()
    return {
        "version": COVERAGE_PLAN_VERSION,
        "book_id": book_id,
        "plan_hash": plan_digest,
        "obligations": obligations,
        "conflicts": conflicts,
        "summary": {
            "total_obligations": len(obligations),
            "exposition_obligations": sum(1 for o in obligations if o["obligation_type"] == "exposition"),
            "quiz_obligations": sum(1 for o in obligations if o["obligation_type"] == "quiz"),
            "conflict_count": len(conflicts),
        },
    }


def _page_field(obj: Any, name: str, default: Any = None) -> Any:
    return obj.get(name, default) if isinstance(obj, dict) else getattr(obj, name, default)


def _token_present(token: str, haystack_norm: str) -> bool:
    t = _canonicalize_chain(token)
    if not t:
        return True
    h = _canonicalize_chain(haystack_norm)
    return t in h


def _filter_need_tokens(tokens: Iterable[str]) -> list[str]:
    cleaned: list[str] = []
    for raw in tokens or []:
        t = str(raw or "").strip()
        # ``distinctive_tokens`` may retain the numeric ``Ví dụ N:`` marker
        # when the first assignment is extracted.  It is a source-label
        # artifact, not a required mathematical assertion.  Strip only this
        # narrow prefix so genuine ratios/identifiers stay fail-closed.
        t = re.sub(r"^\d{1,3}[:.](?=[a-z])", "", t)
        if t.count("=") > 1 and re.search(r",[a-z][a-z0-9_]*=", t):
            for assignment in re.split(r",(?=[a-z][a-z0-9_]*=)", t):
                if 2 <= len(assignment) <= 44 and assignment.count("=") == 1:
                    cleaned.append(assignment)
            continue
        if 2 <= len(t) <= 44 and t.count("=") <= 1 and ":" not in t:
            cleaned.append(t)
    return list(dict.fromkeys(cleaned))


def _canonicalize_chain(value: str) -> str:
    """Canonicalize presentation-only TeX spacing, delimiters, multiplication marks, and safe subscripts."""
    text = norm_match(value).replace("$", "")
    return text.replace("×", "*").replace("·", "*")


# Reject expression continuations, units, and decimal digits even across closing delimiters.
_CHAIN_END = r"(?![\w^{*/+=\\-]|\)+[\w^{*/+=\\-]|[)|]+[+*/^={\\-]|\)*,\d)"
_TEX_INTEGER_FRACTION_RE = re.compile(
    r"\\[dt]?frac\s*(\{\s*[+-]?\d+\s*\}|[0-9])\s*(\{\s*\d+\s*\}|[0-9])"
)
_PLAIN_INTEGER_FRACTION_RE = re.compile(
    r"(?<![0-9a-z_])(\([+-]?\d+\)|\d+)/(\d+)(?![0-9a-z_.])"
)


def _canonicalize_integer_fractions(value: str) -> str:
    """Normalize only literal integer fractions; keep both operands and their grouping."""
    def tex_fraction(match: re.Match[str]) -> str:
        numerator = re.sub(r"\s+", "", match.group(1).strip("{}"))
        denominator = re.sub(r"\s+", "", match.group(2).strip("{}"))
        if not denominator.strip("0"):
            return match.group(0)
        return f"({numerator})/({denominator})"

    text = _canonicalize_chain(_TEX_INTEGER_FRACTION_RE.sub(tex_fraction, value))

    def plain_fraction(match: re.Match[str]) -> str:
        numerator, denominator = match.groups()
        if not denominator.strip("0"):
            return match.group(0)
        if not numerator.startswith("("):
            numerator = f"({numerator})"
        return f"{numerator}/({denominator})"

    return _PLAIN_INTEGER_FRACTION_RE.sub(plain_fraction, text)


def _mark_math_boundaries(value: str) -> str:
    # Preserve explicit math delimiters before whitespace normalization joins prose.
    def mark(match: re.Match[str]) -> str:
        if match.group(0)[-1] in "([":
            before = match.start()
            if before and (value[before - 1].isalnum() or value[before - 1] == "_"):
                return ""
            return "|"
        after = match.end()
        # A closing math delimiter immediately followed by a TeX word macro
        # (for example ``\)\text{m}``) still belongs to the same expression;
        # do not insert a boundary that would let a bare fraction match before
        # its trailing unit.
        if after < len(value) and re.match(r"\\(?:text|mathrm|mathbf)\b", value[after:]):
            return ""
        if after < len(value) and (value[after].isalnum() or value[after] == "_"):
            return ""
        return "|"

    return re.sub(r"\\{1,2}[\[\]()]|[$]", mark, value)


def _tex_integer_fraction_chain_present(chain: str, raw_haystack: str) -> bool:
    """Compare complete chains containing supported numeric TeX fractions, without evaluating math."""
    if not _TEX_INTEGER_FRACTION_RE.search(raw_haystack):
        return False
    expected = _canonicalize_integer_fractions(chain)
    if expected == _canonicalize_chain(chain):
        return False
    actual = _canonicalize_integer_fractions(_mark_math_boundaries(raw_haystack))
    return bool(re.search(r"(?<!\w)" + re.escape(expected) + _CHAIN_END, actual))


def _chain_present(chain: str, haystack_canon: str) -> bool:
    c = _canonicalize_chain(chain)
    if not c:
        return True
    pat = (r"(?<!\w)" if c[0].isalnum() or c[0] in "([" else "") + re.escape(c) + (_CHAIN_END if c[-1].isdigit() else "")
    return bool(re.search(pat, haystack_canon))


def _split_atomic_chains(tokens: Iterable[str]) -> list[str]:
    chains: list[str] = []
    for tok in tokens or []:
        if tok.count("=") > 1 or (";" in tok and "=" in tok):
            for part in tok.split(";"):
                p = part.strip()
                if "=" in p:
                    chains.append(p)
    return list(dict.fromkeys(chains))


def _looks_like_unsupported_format(chain: str, raw_haystack: str) -> bool:
    if not raw_haystack or "=" not in chain:
        return False
    parts = chain.split("=")
    prefix = _canonicalize_chain("=".join(parts[:-1]))
    if not prefix:
        return False
    raw_compact = re.sub(r"[ \t\r]+", "", re.sub(r"_(?:\{([a-zA-Z0-9]+)\}|([a-zA-Z0-9]))", r"\1\2", raw_haystack))
    raw_compact = raw_compact.replace("₁", "1").replace("₂", "2").replace("₀", "0").casefold()
    raw_compact = re.sub(r"\\(?:times|cdot)(?![a-zA-Z])", "*", raw_compact).replace("×", "*").replace("·", "*")
    for match in re.finditer(re.escape(prefix) + r"=", raw_compact):
        tail = raw_compact[match.end():match.end() + 50]
        # Stop at the end of the current expression/clause so a later formula cannot mask a wrong number.
        clause = re.split(r"[,;.\n|$]|\\\)|\\\]", tail, maxsplit=1)[0]
        if _UNSUPPORTED_TEX_MACRO_RE.search(clause):
            return True
    return False


def _flatten_payload_text(obj: Any) -> str:
    if obj is None:
        return ""
    if isinstance(obj, str):
        return obj
    if isinstance(obj, (int, float, bool)):
        return str(obj)
    if isinstance(obj, dict):
        parts = [_flatten_payload_text(v) for v in obj.values()]
        return "\n|\n".join(p for p in parts if p)
    if isinstance(obj, (list, tuple)):
        parts = [_flatten_payload_text(v) for v in obj]
        return "\n|\n".join(p for p in parts if p)
    return str(obj)


def _teaching_bodies(payload: Any) -> list[str]:
    """Keep teaching prose separate from prompts, headings, and other metadata."""
    if not isinstance(payload, dict):
        return []
    bodies = [payload[k] for k in ("body", "markdown", "content", "text") if isinstance(payload.get(k), str)]
    for subsection in payload.get("subsections") or []:
        if isinstance(subsection, dict) and isinstance(subsection.get("body"), str):
            bodies.append(subsection["body"])
    return bodies


# Objective text contains instructional verbs and workflow prose in addition
# to the domain terms a lesson must actually teach.  Keep this list narrow so
# the matcher cannot pass on a generic title or a single verb.
_OBJECTIVE_GENERIC_WORDS = {
    "skill", "objective", "nhận", "diện", "tính", "đúng", "chọn", "phân", "tích",
    "áp", "dụng", "kèm", "đơn", "vị", "từ", "hai", "còn", "lại", "chuyển", "đổi",
    "quan", "hệ", "tiên", "quyết", "có", "thể", "đề", "xuất", "người", "quản", "lý",
    "kiểm", "tra", "đây", "là", "không", "phải", "quy", "định", "bắt", "buộc", "của",
    "bộ", "gdđt",
}
_OBJECTIVE_SYMBOL_RE = re.compile(
    r"(?<![A-Za-zÀ-ỹ])(?:kWh|kW|W|J|V|A|Ω|U|I|R|P|E|t|h|s|giờ|giây)(?![A-Za-zÀ-ỹ])",
    re.IGNORECASE,
)


def _objective_components(value: Any) -> tuple[set[str], set[str]]:
    """Return conservative domain words and symbols from a source objective."""
    text = str(value or "")
    text = re.split(r"(?i)\bquan\s*hệ\s+tiên\s+quyết\b", text, maxsplit=1)[0]
    text = re.sub(r"(?i)\bskill\s+\d+\s*:\s*|\bobjective\s*:\s*", "", text)
    words = {
        token.casefold()
        for token in re.findall(r"[A-Za-zÀ-ỹĐđ]{2,}", text)
        if token.casefold() not in _OBJECTIVE_GENERIC_WORDS
    }
    symbols = {token.casefold() for token in _OBJECTIVE_SYMBOL_RE.findall(text)}
    return words, symbols


def _audit_learning_objective(ob: dict[str, Any], page_list: list[Any]) -> dict[str, Any]:
    """Verify an objective from explicit block metadata plus teaching bodies.

    Objectives can intentionally span a small set of lessons (for example the
    source's series-and-parallel skill).  We therefore select only teaching
    blocks whose explicit ``params.objectives`` share at least two domain words
    or two source symbols, then require the same evidence in their bodies.
    Page titles, chapter titles, summaries, and generated prose outside those
    bodies are never used as proof.
    """
    source_words, source_symbols = _objective_components(ob.get("quote", ""))
    if not source_words and not source_symbols:
        return {"status": "UNVERIFIED", "reason": "NO_DETERMINISTIC_OBJECTIVE_TERMS", "pointer": "", "missing_tokens": []}

    selected: list[tuple[str, set[str], set[str], set[str], set[str]]] = []
    min_word_hits = 1 if len(source_words) <= 1 else 2
    min_symbol_hits = 1 if len(source_symbols) <= 1 else 2
    for page in page_list:
        pid = str(_page_field(page, "id", "") or "")
        for block in _page_field(page, "blocks", []) or []:
            bid = str(_page_field(block, "id", "") or "")
            raw_type = _page_field(block, "type", "")
            block_type = str(getattr(raw_type, "value", raw_type) or "").casefold()
            if block_type not in {"section", "text", "example"}:
                continue
            params = _page_field(block, "params", {}) or {}
            explicit = params.get("objectives") if isinstance(params, dict) else None
            if not isinstance(explicit, list) or not explicit:
                continue
            explicit_words: set[str] = set()
            explicit_symbols: set[str] = set()
            for objective in explicit:
                words, symbols = _objective_components(objective)
                explicit_words.update(words)
                explicit_symbols.update(symbols)
            word_hits = len(source_words & explicit_words)
            symbol_hits = len(source_symbols & explicit_symbols)
            if word_hits < min_word_hits and symbol_hits < min_symbol_hits:
                continue
            payload = _page_field(block, "payload", {}) or {}
            body_text = "\n".join(_teaching_bodies(payload))
            body_words, body_symbols = _objective_components(body_text)
            selected.append((f"{pid}/{bid}", explicit_words, explicit_symbols, body_words, body_symbols))

    if not selected:
        return {
            "status": "MISSING",
            "reason": "OBJECTIVE_METADATA_NOT_BOUND_TO_TEACHING_BLOCK",
            "pointer": "",
            "missing_tokens": sorted(source_words | source_symbols),
        }

    explicit_words = set().union(*(row[1] for row in selected))
    explicit_symbols = set().union(*(row[2] for row in selected))
    body_words = set().union(*(row[3] for row in selected))
    body_symbols = set().union(*(row[4] for row in selected))
    word_ratio = len(source_words & body_words) / max(1, len(source_words))
    symbol_ratio = len(source_symbols & body_symbols) / max(1, len(source_symbols))
    explicit_ok = (
        len(source_words & explicit_words) >= min_word_hits
        or len(source_symbols & explicit_symbols) >= min_symbol_hits
    )
    symbol_backed = len(source_symbols) >= 2 and symbol_ratio >= 0.6
    body_ok = (symbol_backed or not source_words or word_ratio >= 0.6) and (
        not source_symbols or symbol_ratio >= 0.6
    )
    best = max(
        selected,
        key=lambda row: (len(source_words & row[1]) + len(source_symbols & row[2]), row[0]),
    )
    if explicit_ok and body_ok:
        return {
            "status": "EQUIVALENT_VERIFIED",
            "reason": "OBJECTIVE_METADATA_AND_TEACHING_EVIDENCE_VERIFIED",
            "pointer": best[0],
            "missing_tokens": [],
        }
    missing = sorted((source_words - body_words) | (source_symbols - body_symbols))
    return {
        "status": "PARTIAL",
        "reason": "OBJECTIVE_TEACHING_EVIDENCE_INCOMPLETE",
        "pointer": best[0],
        "missing_tokens": missing,
    }


def _is_viete_outputs_subpart(subpart: str) -> bool:
    return norm_match(subpart).rstrip(".!?") == "tínhtổng,tíchvàbìnhphươnghiệuhainghiệm"


_VIETE_SUM_SYMBOLIC = frozenset({"-b/a", "-b/(a)", "-(b)/a", "-(b)/(a)", "s"})
_VIETE_PROD_SYMBOLIC = frozenset({"c/a", "c/(a)", "(c)/(a)", "p"})
_VIETE_DIFF_SQ_SYMBOLIC = frozenset({
    "(x2-x1)^2",
    "x1^2-2x1x2+x2^2",
    "x1^2+x2^2-2x1x2",
    "(x1+x2)^2-4x1x2",
    "(x2+x1)^2-4x1x2",
    "(x1+x2)^2-4x2x1",
    "s^2-4p",
    "(x1+x2)^2-4p",
    "s^2-4x1x2",
})
_VIETE_S_ALIAS_SYMBOLIC = frozenset({"x1+x2", "x2+x1", "-b/a", "-b/(a)", "-(b)/a", "-(b)/(a)"})
_VIETE_P_ALIAS_SYMBOLIC = frozenset({"x1x2", "x2x1", "c/a", "c/(a)", "(c)/(a)"})
_VIETE_ARITH_RE = re.compile(r"^[0-9+\-*/^(),.]+$")


def _parse_viete_ast(expr: str) -> ast.Expression | None:
    if not expr or len(expr) > 64:
        return None
    normalized = re.sub(r"(?<=\d),(?=\d)", ".", expr)
    if not _VIETE_ARITH_RE.fullmatch(normalized):
        return None
    try:
        return ast.parse(normalized.replace("^", "**"), mode="eval")
    except SyntaxError:
        return None


def _eval_viete_ast_node(node: ast.AST) -> Fraction | None:
    if isinstance(node, ast.Constant) and type(node.value) in (int, float):
        return Fraction(str(node.value))
    if isinstance(node, ast.UnaryOp) and isinstance(node.op, (ast.UAdd, ast.USub)):
        val = _eval_viete_ast_node(node.operand)
        if val is None:
            return None
        return val if isinstance(node.op, ast.UAdd) else -val
    if isinstance(node, ast.BinOp):
        left = _eval_viete_ast_node(node.left)
        right = _eval_viete_ast_node(node.right)
        if left is None or right is None:
            return None
        if isinstance(node.op, ast.Add):
            return left + right
        if isinstance(node.op, ast.Sub):
            return left - right
        if isinstance(node.op, ast.Mult):
            return left * right
        if isinstance(node.op, ast.Div):
            return None if right == 0 else left / right
        if isinstance(node.op, ast.Pow):
            if right.denominator != 1 or abs(right.numerator) > 6:
                return None
            exp = right.numerator
            if left == 0 and exp < 0:
                return None
            return left ** exp
    return None


def _as_literal_int(node: ast.AST) -> int | None:
    if isinstance(node, ast.Constant) and type(node.value) is int:
        return node.value
    if isinstance(node, ast.UnaryOp) and isinstance(node.op, (ast.UAdd, ast.USub)):
        val = _as_literal_int(node.operand)
        if val is None:
            return None
        return val if isinstance(node.op, ast.UAdd) else -val
    return None


def _extract_viete_chains(text: str, lhs: str) -> list[list[str]]:
    start = r"(?<![\w+*/^\\-])"
    pattern = re.compile(start + re.escape(lhs) + r"=([^|;\n]*?)(?=(?<!\d),|,(?!\d)|[|;\n]|$)")
    chains: list[list[str]] = []
    for match in pattern.finditer(text):
        rhs = re.sub(r"[.!?]+$", "", match.group(1).strip())
        if not rhs:
            chains.append([])
            continue
        chains.append([seg.strip() for seg in rhs.split("=")])
    return chains


def _check_viete_chains(
    text: str,
    lhs: str,
    expected: int,
    allowed_symbolic: frozenset[str],
    *,
    root_pair: tuple[int, int] | None = None,
    pair_op: type[ast.operator] | None = None,
) -> tuple[bool, bool, bool]:
    """Return (valid, used_s_alias, used_p_alias) for all occurrences of ``lhs=...``."""
    chains = _extract_viete_chains(text, lhs)
    if not chains:
        return False, False, False
    expected_frac = Fraction(expected)
    expected_text = str(expected)
    has_numeric_result = False
    used_s = False
    used_p = False
    for segments in chains:
        if not segments or any(not seg for seg in segments):
            return False, used_s, used_p
        for seg in segments:
            if seg in allowed_symbolic:
                if "s" in seg:
                    used_s = True
                if "p" in seg:
                    used_p = True
                continue
            tree = _parse_viete_ast(seg)
            if tree is None:
                return False, used_s, used_p
            if root_pair is not None and pair_op is not None and isinstance(tree.body, ast.BinOp) and isinstance(tree.body.op, pair_op):
                lv = _as_literal_int(tree.body.left)
                rv = _as_literal_int(tree.body.right)
                if lv is not None and rv is not None and sorted((lv, rv)) != sorted(root_pair):
                    return False, used_s, used_p
            val = _eval_viete_ast_node(tree.body)
            if val is None or val != expected_frac:
                return False, used_s, used_p
            if seg == expected_text:
                has_numeric_result = True
    return has_numeric_result, used_s, used_p


def _verify_viete_outputs(ob: dict[str, Any], bodies: Iterable[tuple[str, str]]) -> str:
    """Verify this exercise from its paired answer and one complete teaching block.

    A section block may split one worked solution across several subsections.
    Keep that block boundary intact while joining its teaching bodies so a
    complete solution is not rejected merely because the explanation is
    chunked.  Equivalent symbolic Viète derivations (e.g. ``-b/a``, ``c/a``,
    ``(x1+x2)^2-4x1x2``, ``S^2-4P``) are accepted when mathematically valid and
    backed by the exact verified numeric results; missing, contradictory, or
    wrong assignments still fail closed.
    """
    equations = [
        m for token in ob.get("required_tokens") or []
        if (m := re.fullmatch(r"(\d{0,4})x\^2([+-]\d{1,4})x([+-]\d{1,4})=0", _canonicalize_chain(token)))
    ]
    answer = _canonicalize_chain(ob.get("answer_quote") or "")
    roots = re.search(r"hainghiệmlàx=(\d{1,4})vàx=(\d{1,4})" + _CHAIN_END, answer)
    outputs = re.search(r"tổngbằng(\d{1,6}),tíchbằng(\d{1,6})" + _CHAIN_END, answer)
    difference = re.search(r"\(x1-x2\)\^2=(\d{1,6})" + _CHAIN_END, answer)
    if len(equations) != 1 or not roots or not outputs or not difference:
        return ""
    if answer.count("hainghiệmlàx=") != 1 or answer.count("tổngbằng") != 1 or answer.count("(x1-x2)^2=") != 1:
        return ""
    eq = equations[0]
    first, second = map(int, roots.groups())
    total, product = map(int, outputs.groups())
    diff_sq = int(difference.group(1))
    from .integrity import verify_quadratic_viete

    verified = verify_quadratic_viete(
        int(eq.group(1) or 1), int(eq.group(2)), int(eq.group(3)),
        claimed_roots=[first, second], claimed_sum=total,
        claimed_product=product, claimed_diff_sq=diff_sq,
    )
    if verified["status"] != "VERIFIED":
        return ""

    grouped_bodies: dict[str, list[str]] = {}
    for pointer, body in bodies:
        grouped_bodies.setdefault(pointer, []).append(body)

    def every_root_assignment_matches(text: str, lhs: str, expected: int) -> bool:
        start = r"(?<![\w+*/^\\-])"
        assignment = re.compile(
            start
            + re.escape(lhs)
            + r"=([^|;\n]*?)(?=,?\s*x[12]\s*=|[|;\n]|$)"
        )
        matches = list(assignment.finditer(text))
        if not matches:
            return False
        expected_text = str(expected)
        for match in matches:
            rhs = re.sub(r"\s+", "", match.group(1)).rstrip(".!?")
            if rhs != expected_text and not rhs.endswith(f"={expected_text}"):
                return False
        return True

    for pointer, body_parts in grouped_bodies.items():
        # Prefer a self-contained subsection.  If the block deliberately
        # splits the proof, retry once with all of that block's bodies joined.
        candidates = [*body_parts]
        if len(body_parts) > 1:
            candidates.append("\n".join(body_parts))
        for body in candidates:
            text = _canonicalize_chain(_mark_math_boundaries(body))
            if not _chain_present(eq.group(0), text):
                continue
            for x1, x2 in ((first, second), (second, first)):
                if not (
                    every_root_assignment_matches(text, "x1", x1)
                    and every_root_assignment_matches(text, "x2", x2)
                ):
                    continue
                sum_ok, sum_s, sum_p = _check_viete_chains(
                    text, "x1+x2", total, _VIETE_SUM_SYMBOLIC,
                    root_pair=(x1, x2), pair_op=ast.Add,
                )
                prod_ok, prod_s, prod_p = _check_viete_chains(
                    text, "x1x2", product, _VIETE_PROD_SYMBOLIC,
                    root_pair=(x1, x2), pair_op=ast.Mult,
                )
                diff_ok, diff_s, diff_p = _check_viete_chains(
                    text, "(x1-x2)^2", diff_sq, _VIETE_DIFF_SQ_SYMBOLIC,
                )
                if not (sum_ok and prod_ok and diff_ok):
                    continue
                if (sum_s or prod_s or diff_s) and not _check_viete_chains(
                    text, "s", total, _VIETE_S_ALIAS_SYMBOLIC,
                    root_pair=(x1, x2), pair_op=ast.Add,
                )[0]:
                    continue
                if (sum_p or prod_p or diff_p) and not _check_viete_chains(
                    text, "p", product, _VIETE_P_ALIAS_SYMBOLIC,
                    root_pair=(x1, x2), pair_op=ast.Mult,
                )[0]:
                    continue
                return pointer
    return ""


def _numeric_chain_with_steps_present(chain: str, haystack_canon: str) -> bool:
    """Match ``lhs = ... = rhs`` when every intermediate step evaluates identically."""
    c = _canonicalize_chain(chain)
    parts = c.split("=")
    if len(parts) != 2:
        return False
    lhs, rhs = parts[0].strip(), parts[1].strip()
    lhs_tree, rhs_tree = _parse_viete_ast(lhs), _parse_viete_ast(rhs)
    if lhs_tree is None or rhs_tree is None:
        return False
    lhs_val = _eval_viete_ast_node(lhs_tree.body)
    rhs_val = _eval_viete_ast_node(rhs_tree.body)
    if lhs_val is None or rhs_val is None or lhs_val != rhs_val:
        return False
    start = r"(?<![\w+*/^\\-])"
    pat = re.compile(
        start
        + re.escape(lhs)
        + r"=((?:[^=|,;\n]+?=)+)"
        + re.escape(rhs)
        + (_CHAIN_END if rhs[-1].isdigit() else "")
    )
    for match in pat.finditer(haystack_canon):
        steps = [s.strip() for s in match.group(1).strip("=").split("=")]
        if not steps:
            continue
        if all(
            (tree := _parse_viete_ast(step)) is not None
            and _eval_viete_ast_node(tree.body) == lhs_val
            for step in steps
        ):
            return True
    return False


def _diagnose_subpart(subpart: str, haystack_norm: str, raw_haystack: str = "") -> tuple[bool, list[str], str]:
    tokens = _filter_need_tokens(distinctive_tokens(subpart))
    if not tokens:
        # A worked variable declaration is a dimensional obligation, not a
        # requirement to repeat the question's introductory prose verbatim.
        declarations = re.findall(r"(?:Đặt\s+|,\s*)([a-z])\s+là\s+([^,;()]+)", subpart)
        unit = re.search(r"đơn vị\s*:\s*([^()]+)\)", subpart, re.I)
        if len(declarations) >= 2 and unit:
            plain = re.sub(r"[\\${}_*]", "", haystack_norm)
            required = [norm_match(var + " là " + meaning.strip()) for var, meaning in declarations]
            required.append(norm_match(unit[1]))
            missing = [s for s in required if s not in plain]
            return not missing, missing, ("" if not missing else "MISSING_TOKENS")
        # Long equality chains were filtered by the single-equality token limit.
        # Split independent ';'-separated chains and compare each atomically.
        if subpart.count("=") > 1:
            chains = _split_atomic_chains(distinctive_tokens(subpart))
            if chains:
                hay_canon = _canonicalize_chain(
                    _mark_math_boundaries(raw_haystack) if raw_haystack else haystack_norm
                )
                missing = [
                    t for t in chains
                    if not _chain_present(t, hay_canon)
                    and not _tex_integer_fraction_chain_present(t, raw_haystack)
                    and not _numeric_chain_with_steps_present(t, hay_canon)
                ]
                if not missing:
                    return True, [], ""
                unsupported = any(_looks_like_unsupported_format(t, raw_haystack) for t in missing)
                kind = "UNSUPPORTED_EXPRESSION_FORMAT" if unsupported else "MISSING_EXPRESSION_TOKENS"
                return False, missing, kind
        # A prose prefix is not evidence that the substantive clause was taught.
        # Exact full-quote coverage is handled by ``audit_obligations`` above;
        # anything left here needs semantic verification and must remain blocked.
        return False, [], "MISSING_SUBSTANTIVE_SUBPART"
    missing = [t for t in tokens if not _token_present(t, haystack_norm)]
    return not missing, missing, ("" if not missing else "MISSING_TOKENS")


def _check_subpart_tokens(subpart: str, haystack_norm: str) -> tuple[bool, list[str]]:
    ok, missing, _kind = _diagnose_subpart(subpart, haystack_norm)
    return ok, missing


def audit_obligations(plan: dict[str, Any], pages: Iterable[Any]) -> dict[str, Any]:
    """Audit generated pages/blocks against every obligation in *plan*.

    Statuses: EXACT, EQUIVALENT_VERIFIED, PARTIAL, MISSING, INCORRECT, UNVERIFIED.
    A quiz obligation for an EXERCISE is ONLY satisfied by an actual quiz block
    containing a question linked to that source_item_id — lesson prose is never enough.
    """
    page_list = list(pages or [])
    chapter_by_page = {_page_field(p, "id"): _page_field(p, "chapter_id") for p in page_list}
    all_block_texts: list[tuple[str, str, str, str, str]] = []  # (page_id, block_id, block_type, norm_text, raw_text)
    teaching_bodies: dict[tuple[str, str], list[str]] = {}
    quiz_questions: list[tuple[str, str, dict[str, Any]]] = []  # (page_id, block_id, q_dict)

    for pg in page_list:
        pid = str(_page_field(pg, "id", "") or "")
        for blk in _page_field(pg, "blocks", []) or []:
            bid = str(_page_field(blk, "id", "") or "")
            btype_raw = _page_field(blk, "type", "")
            btype = str(getattr(btype_raw, "value", btype_raw) or "").casefold()
            payload = _page_field(blk, "payload", {}) or {}
            status_raw = _page_field(blk, "status", "")
            bstatus = str(getattr(status_raw, "value", status_raw) or "").casefold()
            if bstatus in ("error", "pending"):
                continue
            raw_text = _flatten_payload_text(payload)
            all_block_texts.append((pid, bid, btype, norm_match(raw_text), raw_text))
            if btype in {"section", "text", "example"}:
                teaching_bodies[(pid, bid)] = _teaching_bodies(payload)
            if btype == "quiz" and isinstance(payload, dict):
                for q in payload.get("questions") or []:
                    if isinstance(q, dict):
                        quiz_questions.append((pid, bid, q))

    rows: list[dict[str, Any]] = []
    for ob in plan.get("obligations") or []:
        sid = ob["source_item_id"]
        ob_type = ob["obligation_type"]
        owned = bool(ob.get("instructional_topic"))
        if ob_type == "quiz":
            matched_qs = [
                (pid, bid, q)
                for pid, bid, q in quiz_questions
                if (sid in (q.get("source_item_ids") or []) or q.get("source_item_id") == sid)
                and (not owned or chapter_by_page.get(pid) == ob["owner_chapter_id"])
            ]
            if not matched_qs:
                rows.append({
                    "obligation_id": ob["obligation_id"],
                    "source_item_id": sid,
                    "kind": ob["kind"],
                    "label": ob.get("label", ""),
                    "obligation_type": "quiz",
                    "owner_chapter_id": ob.get("owner_chapter_id", ""),
                    "status": "MISSING",
                    "reason": "QUIZ_OBLIGATION_UNFULFILLED",
                    "pointer": "",
                    "method": "deterministic_quiz_binding",
                    "missing_tokens": ob.get("requested_outputs") or [],
                })
                continue
            pid, bid, q = matched_qs[0]
            q_blob = norm_match(json.dumps(q, ensure_ascii=False, default=str))
            needed = _filter_need_tokens(ob.get("required_tokens") or [])
            out_needed = _filter_need_tokens(ob.get("requested_outputs") or [])
            missing_stem = [t for t in needed if not _token_present(t, q_blob)]
            missing_ans = [t for t in out_needed if not _token_present(t, q_blob)]
            if not missing_stem and not missing_ans:
                exact_stem = norm_match(ob.get("quote") or "") in q_blob
                status = "EXACT" if exact_stem else "EQUIVALENT_VERIFIED"
                reason = "QUIZ_EXACT_MATCH" if exact_stem else "QUIZ_TOKENS_AND_OUTPUTS_VERIFIED"
            else:
                status = "PARTIAL"
                reason = "QUIZ_MISSING_GIVENS_OR_OUTPUTS"
            rows.append({
                "obligation_id": ob["obligation_id"],
                "source_item_id": sid,
                "kind": ob["kind"],
                "label": ob.get("label", ""),
                "obligation_type": "quiz",
                "owner_chapter_id": ob.get("owner_chapter_id", ""),
                "status": status,
                "reason": reason,
                "pointer": f"{pid}/{bid}/{q.get('question_id', '')}",
                "method": "deterministic_token_and_output_check",
                "missing_tokens": list(dict.fromkeys(missing_stem + missing_ans)),
            })
            continue

        if ob["kind"] == "LEARNING_OBJECTIVE":
            objective = _audit_learning_objective(ob, page_list)
            rows.append({
                "obligation_id": ob["obligation_id"],
                "source_item_id": sid,
                "kind": ob["kind"],
                "label": ob.get("label", ""),
                "obligation_type": "exposition",
                "owner_chapter_id": ob.get("owner_chapter_id", ""),
                "status": objective["status"],
                "reason": objective["reason"],
                "pointer": objective["pointer"],
                "method": "deterministic_objective_metadata_and_body_check",
                "missing_tokens": objective["missing_tokens"],
            })
            continue

        # Exposition obligation: inspect non-quiz (or all) blocks, requiring ALL subparts.
        texts = all_block_texts
        if owned:
            texts = [row for row in texts if chapter_by_page.get(row[0]) == ob["owner_chapter_id"]
                     and row[2] in {"section", "text", "example"}]
        combined_norm = " ".join(txt for _p, _b, _t, txt, _r in texts)
        combined_raw = "\n|\n".join(raw_txt for _p, _b, _t, _txt, raw_txt in texts)
        quote_norm = norm_match(ob.get("quote") or "")
        needed = _filter_need_tokens(ob.get("required_tokens") or [])
        subparts = ob.get("subparts") or []
        viete_outputs_required = ob["kind"] == "EXERCISE" and any(
            _is_viete_outputs_subpart(sp) for sp in subparts
        )
        best_ptr = ""
        best_hits = -1
        for pid, bid, _bt, txt, _raw in texts:
            hits = sum(1 for t in needed if _token_present(t, txt))
            if hits > best_hits:
                best_hits = hits
                best_ptr = f"{pid}/{bid}"

        failed_subparts: list[str] = []
        failed_kinds: set[str] = set()
        if not viete_outputs_required and quote_norm and len(quote_norm) >= 16 and quote_norm in combined_norm:
            status = "EXACT"
            reason = "QUOTE_MATCHED"
            missing_tokens: list[str] = []
        else:
            missing_subpart_tokens: list[str] = []
            subparts_ok = 0
            for sp in subparts:
                if viete_outputs_required and _is_viete_outputs_subpart(sp):
                    bodies = [
                        (f"{pid}/{bid}", body) for pid, bid, _bt, _txt, _raw in texts
                        for body in teaching_bodies.get((pid, bid), [])
                    ]
                    proof_pointer = _verify_viete_outputs(ob, bodies)
                    ok = bool(proof_pointer)
                    if proof_pointer:
                        best_ptr = proof_pointer
                    miss, fail_kind = [], "" if ok else "MISSING_SUBSTANTIVE_SUBPART"
                else:
                    ok, miss, fail_kind = _diagnose_subpart(sp, combined_norm, combined_raw)
                if ok:
                    subparts_ok += 1
                else:
                    missing_subpart_tokens.extend(miss)
                    failed_subparts.append(sp)
                    if fail_kind:
                        failed_kinds.add(fail_kind)
            missing_req = [t for t in needed if not _token_present(t, combined_norm)]
            all_missing = list(dict.fromkeys(missing_req + missing_subpart_tokens))
            if not needed and not subparts:
                status = "UNVERIFIED"
                reason = "NO_DETERMINISTIC_TOKENS"
            elif not all_missing and (not subparts or subparts_ok == len(subparts)):
                status = "EQUIVALENT_VERIFIED"
                reason = "ALL_SUBPARTS_AND_TOKENS_VERIFIED"
            elif best_hits > 0 or subparts_ok > 0:
                status = "PARTIAL"
                if not all_missing and failed_subparts:
                    reason = "MISSING_SUBSTANTIVE_SUBPART"
                elif "UNSUPPORTED_EXPRESSION_FORMAT" in failed_kinds and not missing_req:
                    reason = "UNSUPPORTED_EXPRESSION_FORMAT"
                else:
                    reason = "MISSING_SUBPART_OR_EXPRESSION_TOKENS"
            else:
                status = "MISSING"
                reason = "NOT_FOUND_IN_GENERATED_BLOCKS"
            missing_tokens = all_missing

        rows.append({
            "obligation_id": ob["obligation_id"],
            "source_item_id": sid,
            "kind": ob["kind"],
            "label": ob.get("label", ""),
            "obligation_type": "exposition",
            "owner_chapter_id": ob.get("owner_chapter_id", ""),
            "status": status,
            "reason": reason,
            "pointer": best_ptr,
            "method": "deterministic_quadratic_output_check" if viete_outputs_required else "deterministic_subpart_token_check",
            "missing_tokens": missing_tokens,
            **({"missing_subparts": failed_subparts} if failed_subparts else {}),
        })

    required_rows = [
        r for r in rows
        if r["obligation_type"] == "quiz" or r["kind"] in {"EXERCISE", "WORKED_EXAMPLE", "FORMULA", "LEARNING_OBJECTIVE"}
    ]
    blocked_rows = [r for r in required_rows if r["status"] not in {"EXACT", "EQUIVALENT_VERIFIED"}]
    return {
        "version": COVERAGE_PLAN_VERSION,
        "plan_hash": plan.get("plan_hash", ""),
        "rows": rows,
        "required_total": len(required_rows),
        "covered": len(required_rows) - len(blocked_rows),
        "blocked": bool(blocked_rows) or bool(plan.get("conflicts")),
        "missing_quiz_items": [r["source_item_id"] for r in rows if r["obligation_type"] == "quiz" and r["status"] != "EXACT" and r["status"] != "EQUIVALENT_VERIFIED"],
        "missing_exposition_items": [r["source_item_id"] for r in rows if r["obligation_type"] == "exposition" and r["status"] not in {"EXACT", "EQUIVALENT_VERIFIED"}],
    }


__all__ = [
    "COVERAGE_PLAN_VERSION",
    "audit_obligations",
    "build_coverage_plan",
    "parse_atomic_subparts",
]
