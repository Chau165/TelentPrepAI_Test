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
        if not prereq_ids:
            # Chuyển prerequisites (tiêu đề) thành id khi chưa resolve.
            by_title = {}
            rows.append({
                "id": cid, "title": title, "order": order if isinstance(order, int) else index,
                "prerequisite_ids": [], "prerequisites": [str(p) for p in (_get(chapter, "prerequisites", []) or [])],
                "stage": _chapter_stage(chapter), "_raw": chapter,
            })
        else:
            rows.append({
                "id": cid, "title": title, "order": order if isinstance(order, int) else index,
                "prerequisite_ids": prereq_ids,
                "prerequisites": [str(p) for p in (_get(chapter, "prerequisites", []) or [])],
                "stage": _chapter_stage(chapter), "_raw": chapter,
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


def validate_prerequisites(
    chapters: Iterable[Any],
    *,
    concept_graph: Any = None,
    hints: Iterable[dict[str, Any]] | None = None,
) -> dict[str, Any]:
    """Kiểm định tiên quyết của chương và đồ thị khái niệm.

    Trả về {"valid", "violations": [{"code", "detail", ...}], "warnings": [...]}.
    Vi phạm là lỗi cứng (đảo ngược giai đoạn, tham chiếu thiếu, tự tham chiếu,
    thứ tự chương ngược nền tảng); thiếu cạnh tiên quyết nền tảng dù thứ tự
    đúng vẫn được ghi nhận là cảnh báo.
    """
    rows = _normalize_chapters(chapters)
    by_id = {r["id"]: r for r in rows if r["id"]}
    violations: list[dict[str, Any]] = []
    warnings: list[dict[str, Any]] = []
    stage_index = {stage: i for i, stage in enumerate(PHYSICS_STAGE_ORDER)}

    def stage_of(row: dict[str, Any]) -> int | None:
        return stage_index.get(row["stage"]) if row.get("stage") else None

    for row in rows:
        seen: set[str] = set()
        for prereq_id in row["prerequisite_ids"]:
            if prereq_id in seen:
                warnings.append({"code": "DUPLICATE_PREREQUISITE",
                                 "detail": f"Chương {row['title']!r} lặp tiên quyết {prereq_id!r}."})
                continue
            seen.add(prereq_id)
            if prereq_id == row["id"]:
                violations.append({"code": "SELF_PREREQUISITE",
                                   "detail": f"Chương {row['title']!r} tự tham chiếu làm tiên quyết."})
                continue
            prereq = by_id.get(prereq_id)
            if prereq is None:
                violations.append({"code": "UNKNOWN_PREREQUISITE",
                                   "detail": f"Chương {row['title']!r} tham chiếu tiên quyết không tồn tại: {prereq_id!r}."})
                continue
            si, di = stage_of(prereq), stage_of(row)
            if si is not None and di is not None and si > di:
                violations.append({
                    "code": "REVERSED_STAGE_PREREQUISITE",
                    "detail": (f"Tiên quyết đảo ngược: {row['title']!r} (giai đoạn {row['stage']}) "
                               f"đòi học trước {prereq['title']!r} (giai đoạn {prereq['stage']})."),
                    "chapter_id": row["id"], "prerequisite_id": prereq_id,
                })

    # Thứ tự chương: một chương giai đoạn sau không được đứng trước chương nền tảng.
    for i, earlier in enumerate(rows):
        for later in rows[i + 1:]:
            si, sj = stage_of(earlier), stage_of(later)
            if si is not None and sj is not None and si > sj:
                violations.append({
                    "code": "ORDER_INVERSION",
                    "detail": (f"Thứ tự chương đảo ngược: {earlier['title']!r} (giai đoạn {earlier['stage']}) "
                               f"đứng trước {later['title']!r} (giai đoạn {later['stage']})."),
                    "chapter_id": earlier["id"], "prerequisite_id": later["id"],
                })

    # Thiếu tiên quyết nền tảng (cảnh báo): chương Ohm/series/power cần đại lượng đứng trước.
    quantities_rows = [r for r in rows if r.get("stage") == "quantities"]
    if quantities_rows:
        qty_ids = {r["id"] for r in quantities_rows}
        for row in rows:
            if row.get("stage") in ("ohm", "series_parallel", "power_energy"):
                # Tổ tiên qua prerequisite_ids (đệ quy giới hạn).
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

    # Đồ thị khái niệm: cạnh depends_on src(giai đoạn cao) -> dst(giai đoạn founded) là đảo ngược.
    if concept_graph is not None:
        nodes = _get(concept_graph, "nodes", []) or []
        edges = _get(concept_graph, "edges", []) or []
        node_by_id: dict[str, Any] = {}
        for node in nodes:
            nid = str(_get(node, "id", "") or "")
            if nid:
                node_by_id[nid] = node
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
            src_stage = classify_physics_stage(
                f"{_get(src_node, 'label', '')} {src.replace('_', ' ')} "
                f"{(_get(by_id.get(str(_get(src_node, 'chapter_id', '')), {}), 'title', '') if _get(src_node, 'chapter_id', '') in by_id else '')}")
            dst_stage = classify_physics_stage(
                f"{_get(dst_node, 'label', '')} {dst.replace('_', ' ')} "
                f"{(_get(by_id.get(str(_get(dst_node, 'chapter_id', '')), {}), 'title', '') if _get(dst_node, 'chapter_id', '') in by_id else '')}")
            if src_stage and dst_stage and stage_index[src_stage] > stage_index[dst_stage]:
                violations.append({
                    "code": "REVERSED_CONCEPT_EDGE",
                    "detail": (f"Cạnh tiên quyết đảo ngược: {_get(src_node, 'label', src)!r} (giai đoạn {src_stage}) -> "
                               f"{_get(dst_node, 'label', dst)!r} (giai đoạn {dst_stage}); "
                               f"theo ngữ nghĩa, src phải học trước dst."),
                })

    # Gợi ý tường minh từ PDF: {"before_stage", "after_stage", "source"}.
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
                violations.append({
                    "code": "PREREQUISITE_HINT_VIOLATION",
                    "detail": (f"Vi phạm gợi ý tiên quyết trong nguồn ({hint.get('source', '')}): giai đoạn "
                               f"{before_stage} phải trước {after_stage}."),
                })

    return {
        "valid": not violations,
        "violations": violations,
        "warnings": warnings,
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
    "classify_physics_stage",
    "hints_from_manifest",
    "validate_prerequisites",
]
