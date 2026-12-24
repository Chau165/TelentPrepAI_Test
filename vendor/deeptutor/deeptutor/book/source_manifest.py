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

MANIFEST_VERSION = "source-content-manifest-v1"

_KINDS_REQUIRED = {"LEARNING_OBJECTIVE", "FORMULA", "WORKED_EXAMPLE", "EXERCISE", "ANSWER"}


def norm_match(value: Any) -> str:
    """Chuẩn hóa để so khớp: bỏ khoảng trắng, gộp ký hiệu, xử lý phân tách nghìn/nghìn."""
    text = unicodedata.normalize("NFKC", str(value or ""))
    text = text.replace("\\Omega", "Ω").replace("\\text", "")
    text = text.replace("−", "-").replace("–", "-").replace("²", "^2").replace("³", "^3")
    text = text.replace("≠", "!=")
    text = re.sub(r"\s+", "", text)
    # Dấu chấm phân tách nghìn kiểu VN (1.080.000) trước khi xử lý thập phân.
    text = re.sub(r"(?<=\d)\.(?=\d{3}(?:\D|$))", "", text)
    text = re.sub(r"(?<=\d)\.(?=\d)", ",", text)
    return text.casefold()


_UNIT_WORDS = {"v", "a", "w", "kw", "kwh", "j", "ω", "ohm", "ôn", "watt", "ampe", "volt", "joule"}


def _is_math_word(word: str) -> bool:
    if re.fullmatch(r"\([a-z]\)[.,;:]*", word):
        return False  # dấu liệt kê (a), (b) không phải toán
    stripped = word.strip(".,;:()[]{}\"")
    if not stripped:
        return False
    if any(ch in stripped for ch in "=×²³Δ·^!≠"):
        return True
    if re.fullmatch(r"[+\-*/]", stripped):
        return True
    if re.search(r"\d", stripped):
        return True
    if re.fullmatch(r"[a-zA-Z]", stripped):
        return True  # biến số đơn lẻ x, y, a, P, E...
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
        if "=" in token and len(token) >= 3:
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
    # Số + đơn vị trên văn bản gốc (đơn vị viết hoa/ký hiệu để tránh "2 và").
    for match in re.finditer(r"(-?\d[\d\s.,]*?)\s*(kWh|kW|Ω|V|A|W|J)\b", raw):
        tokens.add(norm_match(match.group(1) + match.group(2)))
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
    # (kind, pattern, nhóm nhãn) — thứ tự ưu tiên theo vị trí xuất hiện trong trang.
    ("WORKED_EXAMPLE", re.compile(r"Ví dụ\s+(\d+)\s*:"), "1"),
    ("EXERCISE", re.compile(r"Bài(?:\s*tập)?\s+([A-F])\s*[:—–-]"), "1"),
    ("SKILL_OBJECTIVE", re.compile(r"Skill\s+(\d+)\s*:"), "1"),
]


def build_source_manifest(
    pages: Iterable[str],
    *,
    document_id: str,
    document_sha256: str,
    kb_name: str = "",
) -> dict[str, Any]:
    """Dựng manifest từ danh sách văn bản từng trang PDF (trang tính từ 1)."""
    items: list[dict[str, Any]] = []
    ambiguities: list[dict[str, Any]] = []
    page_texts = [str(p or "") for p in pages]

    seen_formula_keys: set[str] = set()
    for page_index, page_text in enumerate(page_texts, start=1):
        # Mục "Đáp án" cuối cùng trên trang (trang bài tập thường nhắc đáp án
        # ở tiêu đề trước khi liệt kê bài, rồi mới có mục đáp án thật).
        answer_headings = [m.start() for m in re.finditer(r"đáp\s*án", page_text.casefold())]
        answer_section_start = answer_headings[-1] if answer_headings else -1
        found: list[tuple[int, int, str, str]] = []  # start, end(marker), kind, label
        for kind, pattern, group in _MARKERS:
            for match in pattern.finditer(page_text):
                label = match.group(int(group)) if group else ""
                found.append((match.start(), match.end(), kind, label))
        # Đáp án dạng "Bài X:" sau mục Đáp án (Toán trang 6).
        if answer_section_start >= 0:
            for match in re.finditer(r"Bài\s+([A-F])\s*:", page_text[answer_section_start:]):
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

        for idx, (start, _marker_end, kind, label) in enumerate(deduped):
            end = deduped[idx + 1][0] if idx + 1 < len(deduped) else min(len(page_text), start + 700)
            # Đáp án/bài tập kết thúc ở dấu xuống dòng đôi hoặc marker kế tiếp.
            quote = " ".join(page_text[start:end].split())[:700]
            if not quote:
                continue
            real_kind = "LEARNING_OBJECTIVE" if kind == "SKILL_OBJECTIVE" else kind
            items.append({
                "id": _stable_id(document_sha256, real_kind, label, page_index, quote),
                "kind": real_kind,
                "label": label,
                "required": real_kind in _KINDS_REQUIRED and real_kind != "ANSWER",
                "pdf_page": page_index,
                "quote": quote,
                "span": {"start": start, "end": end},
                "chunk_id": _chunk_id(document_sha256, page_index, start, end),
                "required_tokens": distinctive_tokens(quote),
                "expected_tokens": [],
                "confidence": "high",
            })

        # Đáp án bảng Vật lí trang 5: dòng bắt đầu bằng chữ cái và phép tính.
        for match in re.finditer(r"(?m)^\s*([A-F])\s+((?:I|U|R|E|P|1/R)[^\n]{2,80})$", page_text):
            quote = " ".join(match.group(0).split())
            items.append({
                "id": _stable_id(document_sha256, "ANSWER", match.group(1), page_index, quote),
                "kind": "ANSWER",
                "label": match.group(1),
                "required": False,
                "pdf_page": page_index,
                "quote": quote,
                "span": {"start": match.start(), "end": match.end()},
                "chunk_id": _chunk_id(document_sha256, page_index, match.start(), match.end()),
                "required_tokens": distinctive_tokens(quote),
                "expected_tokens": [],
                "confidence": "medium",
            })

        # Công thức độc lập: phương trình trên từng dòng, ngoài thân bài tập/
        # ví dụ/đáp án đã được bao phủ bởi các mục tương ứng.
        marker_spans = [(s, (deduped[i + 1][0] if i + 1 < len(deduped) else len(page_text)))
                        for i, (s, _e, _k, _l) in enumerate(deduped)]
        offset = 0
        for line in page_text.splitlines(keepends=True):
            line_start = offset
            offset += len(line)
            if re.match(r"\s*[A-F]\s+(?:I|U|R|E|P|1/R)\s*=", line):
                continue  # dòng bảng đáp án: đã bao phủ bởi mục ANSWER
            for match in re.finditer(r"([A-Za-z][\w₁₂₀₁₂]*\s*=\s*[^.;\n]{1,60}|1\s*kWh\s*=\s*[\d\s]+J)", line):
                absolute = line_start + match.start()
                if any(start <= absolute < end for start, end in marker_spans):
                    continue
                quote = " ".join(match.group(1).split())[:160]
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
                    "span": {"start": page_text.find(quote[:20]) if quote[:20] in page_text else 0,
                             "end": 0},
                    "chunk_id": _chunk_id(document_sha256, page_index, page_text.find(quote[:20]) if quote[:20] in page_text else 0, 0),
                    "required_tokens": distinctive_tokens(quote) or [key],
                    "expected_tokens": [],
                    "confidence": "high",
                })

        # Định nghĩa chứa đơn vị: tách theo dòng và dấu ";" để không dính
        # tiêu đề trang. Chỉ bắt buộc khi có token số/công thức kiểm chứng được;
        # định nghĩa thuần chữ được liệt kê nhưng để người duyệt đối chiếu.
        for line in page_text.splitlines():
            if "có đơn vị" not in line:
                continue
            for part in line.split(";"):
                if "có đơn vị" not in part:
                    continue
                quote = " ".join(part.split()).strip(" .")[:300]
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
                    "span": {"start": page_text.find(quote[:40]) if quote[:40] in page_text else 0, "end": 0},
                    "chunk_id": _chunk_id(document_sha256, page_index, page_text.find(quote[:40]) if quote[:40] in page_text else 0, 0),
                    "required_tokens": toks,
                    "expected_tokens": [],
                    "confidence": "medium",
                })

        # Hình minh họa.
        for match in re.finditer(r"Hình\s+(\d+)\.\s*([^\n]{0,160})", page_text):
            quote = " ".join(match.group(0).split())[:240]
            items.append({
                "id": _stable_id(document_sha256, "FIGURE", match.group(1), page_index, quote),
                "kind": "FIGURE",
                "label": match.group(1),
                "required": False,
                "pdf_page": page_index,
                "quote": quote,
                "span": {"start": match.start(), "end": match.end()},
                "chunk_id": _chunk_id(document_sha256, page_index, match.start(), match.end()),
                "required_tokens": distinctive_tokens(quote),
                "expected_tokens": [],
                "confidence": "high",
            })

        # Gợi ý tiên quyết tường minh trong PDF.
        for match in re.finditer(r"([A-Za-zÀ-ỹ0-9 ]{0,40}?)\s+trước\s+([A-Za-zÀ-ỹ0-9 ]{0,40})", page_text):
            if "tiên quyết" in page_text[max(0, match.start() - 200):match.start()].casefold() \
                    or "Skill" in page_text[max(0, match.start() - 40):match.end() + 40]:
                quote = " ".join(match.group(0).split())[:240]
                items.append({
                    "id": _stable_id(document_sha256, "PREREQUISITE_HINT", "", page_index, quote),
                    "kind": "PREREQUISITE_HINT",
                    "label": "",
                    "required": False,
                    "pdf_page": page_index,
                    "quote": quote,
                    "span": {"start": match.start(), "end": match.end()},
                    "chunk_id": _chunk_id(document_sha256, page_index, match.start(), match.end()),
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
        "document_id": Path(str(document_id)).name,
        "document_sha256": document_sha256,
        "kb_name": kb_name,
        "page_count": len(page_texts),
        "items": sorted(uniq.values(), key=lambda i: (i["pdf_page"], i["span"]["start"])),
        "ambiguities": ambiguities,
    }


def required_items(manifest: dict[str, Any] | None) -> list[dict[str, Any]]:
    if not manifest:
        return []
    return [i for i in manifest.get("items", []) if i.get("required")]


def _item_status(item: dict[str, Any], candidates_norm: list[tuple[str, str]]) -> dict[str, Any]:
    quote_norm = norm_match(item.get("quote", ""))
    givens = list(item.get("required_tokens") or [])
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
    """Neo bằng chứng chuẩn cho một mục nguồn: SHA + trang + chunk + trích đoạn gốc."""
    document_id = Path(str(item.get("document_id") or "")).name
    return {
        "kind": "kb",
        "kb_name": kb_name or item.get("kb_name", ""),
        "ref": document_id,
        "snippet": str(item.get("quote", ""))[:300],
        "quote": item.get("quote", ""),
        "pdf_page": item.get("pdf_page"),
        "chunk_id": item.get("chunk_id", ""),
        "item_id": item.get("id", ""),
        "document_id": document_id,
        "document_sha256": item.get("document_sha256", ""),
        "source_document_sha256": item.get("document_sha256", ""),
        "origin": "SOURCE_EXACT",
        "verification_status": "UNVERIFIED",
    }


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


def match_items_to_chapter(chapter_title: str, objectives: Iterable[str], manifest: dict[str, Any] | None) -> list[str]:
    """Gán mục nguồn cho chương theo chồng lấp từ khóa + token đơn vị/công thức."""
    if not manifest:
        return []
    chapter_text = f"{chapter_title} " + " ".join(str(o) for o in objectives)
    haystack = norm_match(chapter_text)
    words = {w for w in re.findall(r"[a-zà-ỹ]{4,}", chapter_text.casefold())}
    scored: list[tuple[int, int, str]] = []
    for item in manifest.get("items", []):
        if item["kind"] not in _KINDS_REQUIRED or item["kind"] == "ANSWER":
            continue
        quote_words = {w for w in re.findall(r"[a-zà-ỹ]{4,}", str(item.get("quote", "")).casefold())}
        score = len(words & quote_words)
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
    "MANIFEST_VERSION",
    "anchor_for_item",
    "anchor_from_chunk",
    "build_manifests_for_kbs",
    "build_source_manifest",
    "coverage_audit",
    "distinctive_tokens",
    "match_items_to_chapter",
    "norm_match",
    "render_manifest_block",
    "required_items",
]
