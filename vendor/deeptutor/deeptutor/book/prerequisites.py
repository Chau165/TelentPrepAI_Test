"""Kiểm định tiên quyết ngữ nghĩa cho spine sách.

Ngữ nghĩa cạnh được định nghĩa rõ: với ``depends_on``, ``src`` là khái niệm
tiên quyết phải học trước, ``dst`` là khái niệm phụ thuộc. ``prerequisite_ids``
trên một chương trỏ tới các chương tiên quyết của chương đó.

Lớp kiểm định này vượt qua tính không chu trình thuần túy: một đồ thị có thể
vẫn là DAG nhưng sai sư phạm (ví dụ công suất đứng trước đại lượng U/I/R).
Với Vật lí điện học, thứ tự khái niệm chuẩn là:
đại lượng (U/I/R) → định luật Ohm → mạch nối tiếp/song song → công suất &
điện năng (kWh/J) → ôn tập. Gợi ý tiên quyết tường minh trong PDF (nếu có)
cũng được đối chiếu.
"""
from __future__ import annotations

import re
import unicodedata
from typing import Any, Iterable

# Thứ tự giai đoạn chuẩn cho mạch điện Vật lí 9.
PHYSICS_STAGE_ORDER = ["quantities", "ohm", "series_parallel", "power_energy", "review"]

_STAGE_KEYWORDS: dict[str, tuple[str, ...]] = {
    "quantities": (
        "đại lượng", "hiệu điện thế", "cường độ dòng điện", "dai_luong", "dai luong",
        "hieu dien the", "cuong do dong dien", "quantity", "quantities", "voltage", "current and resistance",
    ),
    "ohm": (
        "ohm", "định luật ohm", "phan tu ohmic", "phần tử ohmic",
    ),
    "series_parallel": (
        "nối tiếp", "song song", "điện trở tương đương", "tương đương",
        "noi_tiep", "song_song", "tuong_duong", "series", "parallel", "equivalent resistance",
    ),
    "power_energy": (
        "công suất", "điện năng", "kwh", "cong_suat", "dien_nang", "power", "energy",
    ),
    "review": (
        "ôn tập", "tong on", "tổng ôn", "on_tap", "review", "revision",
    ),
}

# Ưu tiên nhận diện: ôn tập và công suất/điện năng phải thắng các từ nền (ví dụ
# chương ôn tập nhắc "điện trở tương đương" nhưng vẫn là chương ôn tập).
_STAGE_PRIORITY = ["review", "power_energy", "series_parallel", "ohm", "quantities"]


def _fold(text: str) -> str:
    """Gập dấu để khớp cả slug ASCII lẫn tiếng Việt có dấu."""
    folded = unicodedata.normalize("NFD", str(text or "").casefold())
    folded = "".join(ch for ch in folded if unicodedata.category(ch) != "Mn")
    return folded.replace("đ", "d").replace("Đ", "d")


_FOLDED_KEYWORDS: dict[str, tuple[str, ...]] = {
    stage: tuple(_fold(k) for k in keywords) for stage, keywords in _STAGE_KEYWORDS.items()
}

_MATH_STAGE_KEYWORDS: dict[str, tuple[str, ...]] = {
    "parabola": ("parabol", "y = ax", "y=ax", "do thi ham so", "ham so bac hai", "ham so y"),
    "quadratic": ("phuong trinh bac hai", "biet thuc", "delta", "nghiem kep"),
    "viete": ("vi-et", "viet", "he thuc vi-et", "he thuc viet", "tong va tich"),
    "linear_system": ("he phuong trinh", "hai an", "lap he", "gia vo va but"),
    "review": ("on tap", "tong on", "review", "revision"),
}

_ROLE_KEYWORDS: dict[str, tuple[str, ...]] = {
    "overview": ("overview", "cach doc", "tong quan", "pham vi noi dung", "muc tieu va cau truc"),
    "worked_example": ("vi du", "worked example", "bai giai mau"),
    "practice": ("luyen tap", "bai tap", "practice", "thuc hanh", "van dung"),
    "review": ("on tap", "tong on", "review", "revision", "cung co"),
}


def _detect_subject(rows: list[dict[str, Any]], explicit_subject: str | None) -> str:
    if explicit_subject:
        s = _fold(explicit_subject)
        if any(k in s for k in ("math", "toan")):
            return "math"
        if any(k in s for k in ("phys", "vat li", "vat ly", "khtn", "dien")):
            return "physics"
        return "generic"
    corpus = _fold(" ".join(f"{r.get('title', '')} {' '.join(str(o) for o in (r.get('objectives') or []))}" for r in rows))
    phys_hits = sum(1 for k in ("ohm", "dien tro", "hieu dien the", "cuong do dong dien", "cong suat dien", "dien nang", "kwh") if k in corpus)
    math_hits = sum(1 for k in ("parabol", "vi-et", "viet", "biet thuc", "phuong trinh bac hai", "he phuong trinh", "y = ax") if k in corpus)
    if phys_hits > math_hits and phys_hits > 0:
        return "physics"
    if math_hits > phys_hits and math_hits > 0:
        return "math"
    return "generic"


def classify_chapter_role(chapter: Any) -> str:
    raw_type = _get(chapter, "content_type", "")
    raw_val = _fold(getattr(raw_type, "value", raw_type))
    if raw_val in ("overview", "worked_example", "practice", "review"):
        return raw_val
    title = _fold(str(_get(chapter, "title", "") or ""))
    for role in ("overview", "worked_example", "practice", "review"):
        if any(kw in title for kw in _ROLE_KEYWORDS[role]):
            return role
    return "concept"


def classify_math_stage(text: str) -> str | None:
    folded = _fold(text)
    for stage in ("viete", "quadratic", "parabola", "linear_system", "review"):
        if any(keyword in folded for keyword in _MATH_STAGE_KEYWORDS[stage]):
            return stage
    return None


def classify_physics_stage(text: str) -> str | None:
    """Phân loại một tiêu đề/nhãn thành giai đoạn Vật lí, hoặc None nếu không thuộc mạch điện."""
    folded = _fold(text)
    for stage in _STAGE_PRIORITY:
        if any(keyword in folded for keyword in _FOLDED_KEYWORDS[stage]):
            return stage
    return None


def _get(obj: Any, key: str, default: Any = None) -> Any:
    if isinstance(obj, dict):
        return obj.get(key, default)
    value = getattr(obj, key, default)
    if value is None and hasattr(obj, "__pydantic_extra__") and obj.__pydantic_extra__:
        return obj.__pydantic_extra__.get(key, default)
    return value


def _chapter_stage(chapter: Any) -> str | None:
    title = str(_get(chapter, "title", "") or "")
    covers = _get(chapter, "covers", None) or (_get(chapter, "__pydantic_extra__", {}) or {}).get("covers") or []
    covers_text = " ".join(str(c).replace("_", " ") for c in covers) if isinstance(covers, (list, tuple)) else str(covers)
    stage = classify_physics_stage(f"{title} {covers_text}")
    if stage:
        return stage
    objectives = _get(chapter, "learning_objectives", []) or []
    return classify_physics_stage(" ".join(str(o) for o in objectives))


def _normalize_chapters(chapters: Iterable[Any]) -> list[dict[str, Any]]:
    rows: list[dict[str, Any]] = []
    for index, chapter in enumerate(chapters):
        cid = str(_get(chapter, "id", "") or "")
        title = str(_get(chapter, "title", "") or "")
        order = _get(chapter, "order", index)
        prereq_ids = [str(p) for p in (_get(chapter, "prerequisite_ids", []) or []) if str(p).strip()]
        objectives = [str(o) for o in (_get(chapter, "learning_objectives", []) or [])]
        rows.append({
            "id": cid,
            "title": title,
            "order": order if isinstance(order, int) else index,
            "prerequisite_ids": prereq_ids,
            "prerequisites": [str(p) for p in (_get(chapter, "prerequisites", []) or [])],
            "objectives": objectives,
            "role": classify_chapter_role(chapter),
            "stage": _chapter_stage(chapter),
            "_raw": chapter,
        })
    # Resolve prerequisites theo tiêu đề/id duy nhất.
    by_alias: dict[str, list[str]] = {}
    for row in rows:
        for alias in (row["id"], row["title"]):
            if alias.strip():
                by_alias.setdefault(alias.strip().casefold(), []).append(row["id"])
    for row in rows:
        if not row["prerequisite_ids"]:
            resolved: list[str] = []
            for name in row["prerequisites"]:
                matches = by_alias.get(str(name).strip().casefold(), [])
                if len(matches) == 1 and matches[0] != row["id"]:
                    resolved.append(matches[0])
            row["prerequisite_ids"] = resolved
    rows.sort(key=lambda r: r["order"])
    return rows


def _find_cycle_path(node_ids: list[str], prereqs_of: dict[str, list[str]]) -> list[str] | None:
    """DFS trả về đường chu trình chính xác (ví dụ ['c1', 'c2', 'c1']) nếu đồ thị có vòng."""
    color: dict[str, int] = {nid: 0 for nid in node_ids}
    stack: list[str] = []

    def dfs(node: str) -> list[str] | None:
        color[node] = 1
        stack.append(node)
        for nxt in prereqs_of.get(node, []):
            if nxt not in color:
                continue
            if color[nxt] == 1:
                idx = stack.index(nxt)
                return stack[idx:] + [nxt]
            if color[nxt] == 0:
                found = dfs(nxt)
                if found:
                    return found
        stack.pop()
        color[node] = 2
        return None

    for nid in node_ids:
        if color[nid] == 0:
            found = dfs(nid)
            if found:
                return found
    return None


def validate_prerequisites(
    chapters: Iterable[Any],
    *,
    concept_graph: Any = None,
    hints: Iterable[dict[str, Any]] | None = None,
    subject: str | None = None,
    teacher_overrides: Iterable[dict[str, Any]] | None = None,
) -> dict[str, Any]:
    """Kiểm định DAG tiên quyết và gói luật ngữ nghĩa theo môn (Vật lí / Toán / chung).

    Không tự xóa cạnh chu trình. Trả về đường chu trình, vai trò chương,
    giải thích cạnh và danh sách vi phạm/ngoại lệ của giáo viên.
    """
    rows = _normalize_chapters(chapters)
    detected_subject = _detect_subject(rows, subject)
    by_id = {r["id"]: r for r in rows if r["id"]}
    violations: list[dict[str, Any]] = []
    warnings: list[dict[str, Any]] = []
    overridden: list[dict[str, Any]] = []
    edge_rationales: list[dict[str, Any]] = []
    stage_index = {stage: i for i, stage in enumerate(PHYSICS_STAGE_ORDER)}

    # Gán lại stage theo đúng gói luật môn học (tránh áp stage Vật lí lên Toán).
    for row in rows:
        if detected_subject == "math":
            row["stage"] = classify_math_stage(row["title"])
        elif detected_subject == "generic":
            row["stage"] = None

    override_list = [o for o in (teacher_overrides or []) if isinstance(o, dict) and o.get("reason") and o.get("reviewer")]

    def _add_violation(v: dict[str, Any]) -> None:
        matched = next(
            (o for o in override_list
             if o.get("code") == v.get("code")
             and (not o.get("chapter_id") or o.get("chapter_id") == v.get("chapter_id"))
             and (not o.get("prerequisite_id") or o.get("prerequisite_id") == v.get("prerequisite_id"))),
            None,
        )
        if matched:
            overridden.append({**v, "override": matched})
        else:
            violations.append(v)

    def stage_of(row: dict[str, Any]) -> int | None:
        return stage_index.get(row["stage"]) if detected_subject == "physics" and row.get("stage") else None

    # 1. Subject-neutral: tự tham chiếu, đích thiếu, lặp, vai trò overview giữa sách.
    seen_non_overview = False
    for row in rows:
        if row["role"] == "overview":
            if seen_non_overview:
                _add_violation({
                    "code": "MISPLACED_OVERVIEW",
                    "detail": f"Chương giới thiệu/phạm vi {row['title']!r} đặt giữa sách sau chương nội dung.",
                    "chapter_id": row["id"],
                })
        else:
            seen_non_overview = True

        seen: set[str] = set()
        for prereq_id in row["prerequisite_ids"]:
            if prereq_id in seen:
                warnings.append({"code": "DUPLICATE_PREREQUISITE",
                                 "detail": f"Chương {row['title']!r} lặp tiên quyết {prereq_id!r}."})
                continue
            seen.add(prereq_id)
            if prereq_id == row["id"]:
                _add_violation({"code": "SELF_PREREQUISITE",
                                "detail": f"Chương {row['title']!r} tự tham chiếu làm tiên quyết.",
                                "chapter_id": row["id"], "prerequisite_id": prereq_id})
                continue
            prereq = by_id.get(prereq_id)
            if prereq is None:
                _add_violation({"code": "UNKNOWN_PREREQUISITE",
                                "detail": f"Chương {row['title']!r} tham chiếu tiên quyết không tồn tại: {prereq_id!r}.",
                                "chapter_id": row["id"], "prerequisite_id": prereq_id})
                continue
            edge_rationales.append({
                "src": prereq_id,
                "dst": row["id"],
                "subject": detected_subject,
                "src_stage": prereq.get("stage"),
                "dst_stage": row.get("stage"),
            })
            if detected_subject == "physics":
                si, di = stage_of(prereq), stage_of(row)
                if si is not None and di is not None and si > di:
                    _add_violation({
                        "code": "REVERSED_STAGE_PREREQUISITE",
                        "detail": (f"Tiên quyết đảo ngược: {row['title']!r} (giai đoạn {row['stage']}) "
                                   f"đòi học trước {prereq['title']!r} (giai đoạn {prereq['stage']})."),
                        "chapter_id": row["id"], "prerequisite_id": prereq_id,
                    })
            elif detected_subject == "math":
                # Hàm số y=ax² (parabola) không được phụ thuộc cứng vào hệ thức Vi-ét
                if row.get("stage") == "parabola" and prereq.get("stage") == "viete":
                    _add_violation({
                        "code": "SPURIOUS_DEPENDENCY",
                        "detail": (f"Phụ thuộc giả: {row['title']!r} (parabol) không nên đòi học trước "
                                   f"{prereq['title']!r} (Vi-ét) chỉ vì chung từ vựng đại số."),
                        "chapter_id": row["id"], "prerequisite_id": prereq_id,
                    })
                # Khi phương trình bậc hai đòi học trước Vi-ét (ngược logic nghiệm -> Vi-ét)
                if row.get("stage") == "quadratic" and prereq.get("stage") == "viete":
                    _add_violation({
                        "code": "REVERSED_STAGE_PREREQUISITE",
                        "detail": (f"Tiên quyết đảo ngược: {row['title']!r} (phương trình bậc hai) "
                                   f"đòi học trước {prereq['title']!r} (Vi-ét)."),
                        "chapter_id": row["id"], "prerequisite_id": prereq_id,
                    })

    # 2. Subject-neutral: phát hiện chu trình DAG trên tầng chương (giữ nguyên đường chu trình).
    chapter_cycle = _find_cycle_path(
        [r["id"] for r in rows if r["id"]],
        {r["id"]: r["prerequisite_ids"] for r in rows if r["id"]},
    )
    if chapter_cycle:
        _add_violation({
            "code": "CHAPTER_CYCLE",
            "detail": "Chu trình tiên quyết giữa các chương: " + " -> ".join(chapter_cycle),
            "cycle_path": chapter_cycle,
        })

    # 3. Physics rule pack: thứ tự chương + tiên quyết nền tảng.
    if detected_subject == "physics":
        for i, earlier in enumerate(rows):
            for later in rows[i + 1:]:
                si, sj = stage_of(earlier), stage_of(later)
                if si is not None and sj is not None and si > sj:
                    _add_violation({
                        "code": "ORDER_INVERSION",
                        "detail": (f"Thứ tự chương đảo ngược: {earlier['title']!r} (giai đoạn {earlier['stage']}) "
                                   f"đứng trước {later['title']!r} (giai đoạn {later['stage']})."),
                        "chapter_id": earlier["id"], "prerequisite_id": later["id"],
                    })

        quantities_rows = [r for r in rows if r.get("stage") == "quantities"]
        if quantities_rows:
            qty_ids = {r["id"] for r in quantities_rows}
            for row in rows:
                if row.get("stage") in ("ohm", "series_parallel", "power_energy"):
                    ancestors: set[str] = set()
                    stack = list(row["prerequisite_ids"])
                    while stack:
                        cur = stack.pop()
                        if cur in ancestors:
                            continue
                        ancestors.add(cur)
                        node = by_id.get(cur)
                        if node:
                            stack.extend(node["prerequisite_ids"])
                    if not (ancestors & qty_ids):
                        warnings.append({
                            "code": "MISSING_FOUNDATION_PREREQUISITE",
                            "detail": (f"Chương {row['title']!r} chưa khai báo tiên quyết trực tiếp/gián tiếp "
                                       f"tới chương đại lượng {quantities_rows[0]['title']!r}."),
                            "chapter_id": row["id"],
                        })

    # 4. Đồ thị khái niệm: chu trình + cạnh đảo ngược.
    if concept_graph is not None:
        nodes = _get(concept_graph, "nodes", []) or []
        edges = _get(concept_graph, "edges", []) or []
        node_by_id: dict[str, Any] = {}
        for node in nodes:
            nid = str(_get(node, "id", "") or "")
            if nid:
                node_by_id[nid] = node
        concept_owners: dict[str, set[str]] = {}
        for row in rows:
            covers = _get(row["_raw"], "covers", None) or (_get(row["_raw"], "__pydantic_extra__", {}) or {}).get("covers") or []
            if isinstance(covers, (list, tuple)):
                for nid in covers:
                    nid_str = str(nid or "")
                    if nid_str and row["id"]:
                        concept_owners.setdefault(nid_str, set()).add(row["id"])

        def _concept_stage(nid: str, node: Any) -> str | None:
            own_text = f"{_get(node, 'label', '')} {nid.replace('_', ' ')}"
            own_stage = classify_physics_stage(own_text)
            if own_stage:
                return own_stage
            # Shared concepts (covered by multiple chapters) must not borrow the
            # first chapter's title as their stage; only unambiguous owners may.
            owners = concept_owners.get(nid, set())
            if len(owners) == 1:
                owner_id = next(iter(owners))
                owner_title = _get(by_id.get(owner_id, {}), "title", "")
                return classify_physics_stage(f"{own_text} {owner_title}")
            if not owners:
                fallback_id = str(_get(node, "chapter_id", "") or "")
                if fallback_id in by_id:
                    return classify_physics_stage(f"{own_text} {_get(by_id[fallback_id], 'title', '')}")
            return None

        adj: dict[str, list[str]] = {nid: [] for nid in node_by_id}
        for edge in edges:
            if str(_get(edge, "relation", "") or "").casefold() != "depends_on":
                continue
            src = str(_get(edge, "src", "") or "")
            dst = str(_get(edge, "dst", "") or "")
            src_node, dst_node = node_by_id.get(src), node_by_id.get(dst)
            if src_node is None or dst_node is None:
                warnings.append({"code": "UNKNOWN_CONCEPT_IN_EDGE",
                                 "detail": f"Cạnh khái niệm tham chiếu nút không tồn tại: {src!r} -> {dst!r}."})
                continue
            adj.setdefault(src, []).append(dst)
            if detected_subject == "physics":
                src_stage = _concept_stage(src, src_node)
                dst_stage = _concept_stage(dst, dst_node)
                if src_stage and dst_stage and stage_index[src_stage] > stage_index[dst_stage]:
                    _add_violation({
                        "code": "REVERSED_CONCEPT_EDGE",
                        "detail": (f"Cạnh tiên quyết đảo ngược: {_get(src_node, 'label', src)!r} (giai đoạn {src_stage}) -> "
                                   f"{_get(dst_node, 'label', dst)!r} (giai đoạn {dst_stage}); "
                                   f"theo ngữ nghĩa, src phải học trước dst."),
                    })
        concept_cycle = _find_cycle_path(list(node_by_id.keys()), adj)
        if concept_cycle:
            _add_violation({
                "code": "CONCEPT_CYCLE",
                "detail": "Chu trình tiên quyết trên đồ thị khái niệm: " + " -> ".join(concept_cycle),
                "cycle_path": concept_cycle,
            })

    # 5. Gợi ý tường minh từ PDF: {"before_stage", "after_stage", "source"}.
    if hints:
        order = {r["id"]: idx for idx, r in enumerate(rows)}
        for hint in hints:
            before_stage = hint.get("before_stage") if isinstance(hint, dict) else None
            after_stage = hint.get("after_stage") if isinstance(hint, dict) else None
            if not before_stage or not after_stage:
                continue
            before_rows = [r for r in rows if r.get("stage") == before_stage]
            after_rows = [r for r in rows if r.get("stage") == after_stage]
            if before_rows and after_rows and order[before_rows[0]["id"]] > order[after_rows[0]["id"]]:
                _add_violation({
                    "code": "PREREQUISITE_HINT_VIOLATION",
                    "detail": (f"Vi phạm gợi ý tiên quyết trong nguồn ({hint.get('source', '')}): giai đoạn "
                               f"{before_stage} phải trước {after_stage}."),
                })

    return {
        "valid": not violations,
        "subject_pack": detected_subject,
        "violations": violations,
        "warnings": warnings,
        "overridden_violations": overridden,
        "edge_rationales": edge_rationales,
        "roles": {r["id"]: r["role"] for r in rows},
        "stages": {r["id"]: r.get("stage") for r in rows},
    }


def hints_from_manifest(manifests: Iterable[dict[str, Any]]) -> list[dict[str, Any]]:
    """Suy ra cặp giai đoạn từ mục PREREQUISITE_HINT (Skill 1 trước Skill 2/3)."""
    hints: list[dict[str, Any]] = []
    for manifest in manifests or []:
        objectives = [i for i in manifest.get("items", []) if i.get("kind") == "LEARNING_OBJECTIVE"]
        # Map số Skill -> giai đoạn từ trích đoạn mục tiêu.
        skill_stage: dict[str, str] = {}
        for item in objectives:
            m = re.search(r"Skill\s+(\d+)", str(item.get("quote", "")))
            if m:
                stage = classify_physics_stage(str(item.get("quote", "")))
                if stage:
                    skill_stage[m.group(1)] = stage
        if not skill_stage:
            continue
        for item in manifest.get("items", []):
            if item.get("kind") != "PREREQUISITE_HINT":
                continue
            nums = re.findall(r"Skill\s+(\d+)", str(item.get("quote", "")))
            if len(nums) >= 2 and nums[0] in skill_stage and nums[1] in skill_stage:
                hints.append({
                    "before_stage": skill_stage[nums[0]],
                    "after_stage": skill_stage[nums[1]],
                    "source": str(item.get("quote", ""))[:160],
                })
    return hints


__all__ = [
    "PHYSICS_STAGE_ORDER",
    "classify_chapter_role",
    "classify_math_stage",
    "classify_physics_stage",
    "hints_from_manifest",
    "validate_prerequisites",
]
