"""Domain / Topic / Skill Taxonomy Mapping Contract (P1-A).

Aligned with the real Academic Manager schema:
- KnowledgeDomain { id, subject_id, code, name }
- KnowledgeTopic  { id, domain_id, code, name }
- Skill           { id, topic_id, code, name, learning_objective, is_active }

Never fabricates IDs. Distinguishes APPROVED, INFERRED_PENDING_REVIEW, UNMAPPED, CONFLICT.
"""
from __future__ import annotations

import re
from typing import Any, Iterable

TAXONOMY_MAPPING_VERSION = "taxonomy-mapping-v1"

PROVENANCE_APPROVED = "APPROVED"
PROVENANCE_INFERRED = "INFERRED_PENDING_REVIEW"
PROVENANCE_UNMAPPED = "UNMAPPED"
PROVENANCE_CONFLICT = "CONFLICT"

_STOP = {
    "và", "là", "của", "cho", "các", "trong", "một", "những", "được", "tính", "bài", "tập",
    "theo", "khi", "với", "trên", "này", "hoặc", "như", "có", "không", "từ", "đến",
}


def _words(text: str) -> set[str]:
    return {w for w in re.findall(r"[a-zà-ỹ0-9]{2,}", str(text or "").casefold()) if w not in _STOP and not w.isdigit()}


def _chapter_field(ch: Any, name: str, default: Any = None) -> Any:
    return ch.get(name, default) if isinstance(ch, dict) else getattr(ch, name, default)


def build_taxonomy_mappings(
    items: Iterable[dict[str, Any]],
    chapters: Iterable[Any],
    *,
    catalog: dict[str, Any] | None = None,
    approved_overrides: dict[str, list[str]] | None = None,
) -> dict[str, Any]:
    """Map source items -> chapter -> domain -> topic -> skill using ONLY real catalog entries."""
    tax_ver = str((catalog or {}).get("taxonomy_version") or "unconfigured")
    domains = {str(d["id"]): d for d in (catalog or {}).get("domains") or [] if isinstance(d, dict) and d.get("id")}
    topics = {str(t["id"]): t for t in (catalog or {}).get("topics") or [] if isinstance(t, dict) and t.get("id")}
    skills_list = [
        s for s in (catalog or {}).get("skills") or []
        if isinstance(s, dict) and s.get("id") and s.get("is_active", True)
    ]
    skills = {str(s["id"]): s for s in skills_list}

    # Detect duplicate skill names within the same topic -> CONFLICT
    name_to_ids: dict[tuple[str, str], list[str]] = {}
    for s in skills_list:
        key = (str(s.get("topic_id") or ""), " ".join(str(s.get("name") or "").casefold().split()))
        if key[1]:
            name_to_ids.setdefault(key, []).append(str(s["id"]))

    item_chapter: dict[str, str] = {}
    chapter_titles: dict[str, str] = {}
    for ch in chapters or []:
        cid = str(_chapter_field(ch, "id", "") or "")
        chapter_titles[cid] = str(_chapter_field(ch, "title", "") or "")
        for sid in _chapter_field(ch, "source_item_ids", []) or []:
            item_chapter.setdefault(str(sid), cid)

    mappings: list[dict[str, Any]] = []
    for item in items or []:
        item_id = str(item.get("id") or "")
        cid = item_chapter.get(item_id, "")
        if not skills:
            mappings.append({
                "mapping_version": TAXONOMY_MAPPING_VERSION,
                "taxonomy_version": tax_ver,
                "source_item_id": item_id,
                "chapter_id": cid,
                "domain_id": "",
                "topic_id": "",
                "approved_skill_ids": [],
                "suggested_skill_ids": [],
                "provenance": PROVENANCE_UNMAPPED,
                "confidence": 0.0,
                "evidence": "Taxonomy catalog not configured; no IDs fabricated.",
            })
            continue

        override_ids = [str(x) for x in (approved_overrides or {}).get(item_id) or []]
        if override_ids:
            valid_ids = [sid for sid in override_ids if sid in skills]
            if len(valid_ids) != len(override_ids):
                mappings.append({
                    "mapping_version": TAXONOMY_MAPPING_VERSION,
                    "taxonomy_version": tax_ver,
                    "source_item_id": item_id,
                    "chapter_id": cid,
                    "domain_id": "",
                    "topic_id": "",
                    "approved_skill_ids": [],
                    "suggested_skill_ids": [],
                    "provenance": PROVENANCE_CONFLICT,
                    "confidence": 0.0,
                    "evidence": f"Approved override references unknown/inactive skill ID(s): {sorted(set(override_ids) - set(valid_ids))}",
                })
                continue
            sk = skills[valid_ids[0]]
            tid = str(sk.get("topic_id") or "")
            did = str((topics.get(tid) or {}).get("domain_id") or "")
            mappings.append({
                "mapping_version": TAXONOMY_MAPPING_VERSION,
                "taxonomy_version": tax_ver,
                "source_item_id": item_id,
                "chapter_id": cid,
                "domain_id": did if did in domains else "",
                "topic_id": tid if tid in topics else "",
                "approved_skill_ids": valid_ids,
                "suggested_skill_ids": valid_ids,
                "provenance": PROVENANCE_APPROVED,
                "confidence": 1.0,
                "evidence": "Explicitly approved taxonomy mapping.",
            })
            continue

        # Score real catalog skills primarily from the item quote itself;
        # require at least one direct item-quote match so unrelated items do
        # not inherit a chapter's skill solely from chapter title words.
        item_words = _words(str(item.get("quote", "")))
        hay = item_words | _words(chapter_titles.get(cid, ""))
        scored: list[tuple[int, dict[str, Any]]] = []
        for s in skills_list:
            sw = _words(f"{s.get('name', '')} {s.get('learning_objective', '')}")
            direct = len(item_words & sw)
            overlap = len(hay & sw)
            if direct >= 1 and overlap >= 2:
                scored.append((overlap, s))
        scored.sort(key=lambda t: (-t[0], str(t[1]["id"])))
        if not scored:
            mappings.append({
                "mapping_version": TAXONOMY_MAPPING_VERSION,
                "taxonomy_version": tax_ver,
                "source_item_id": item_id,
                "chapter_id": cid,
                "domain_id": "",
                "topic_id": "",
                "approved_skill_ids": [],
                "suggested_skill_ids": [],
                "provenance": PROVENANCE_UNMAPPED,
                "confidence": 0.0,
                "evidence": "No matching active skill in taxonomy catalog.",
            })
            continue

        top_score, top_skill = scored[0]
        tied = [s for sc, s in scored if sc == top_score]
        dup_key = (str(top_skill.get("topic_id") or ""), " ".join(str(top_skill.get("name") or "").casefold().split()))
        if len(tied) > 1 or len(name_to_ids.get(dup_key, [])) > 1:
            mappings.append({
                "mapping_version": TAXONOMY_MAPPING_VERSION,
                "taxonomy_version": tax_ver,
                "source_item_id": item_id,
                "chapter_id": cid,
                "domain_id": "",
                "topic_id": str(top_skill.get("topic_id") or ""),
                "approved_skill_ids": [],
                "suggested_skill_ids": [str(s["id"]) for s in tied],
                "provenance": PROVENANCE_CONFLICT,
                "confidence": 0.4,
                "evidence": "Ambiguous or duplicate skill name in catalog; requires human disambiguation.",
            })
            continue

        tid = str(top_skill.get("topic_id") or "")
        did = str((topics.get(tid) or {}).get("domain_id") or "")
        mappings.append({
            "mapping_version": TAXONOMY_MAPPING_VERSION,
            "taxonomy_version": tax_ver,
            "source_item_id": item_id,
            "chapter_id": cid,
            "domain_id": did if did in domains else "",
            "topic_id": tid if tid in topics else "",
            "approved_skill_ids": [],
            "suggested_skill_ids": [str(top_skill["id"])],
            "provenance": PROVENANCE_INFERRED,
            "confidence": round(min(0.9, 0.4 + 0.1 * top_score), 2),
            "evidence": f"Lexical overlap ({top_score} tokens) with real skill {top_skill.get('code') or top_skill['id']}; pending human approval.",
        })

    return {
        "mapping_version": TAXONOMY_MAPPING_VERSION,
        "taxonomy_version": tax_ver,
        "mappings": mappings,
        "summary": {
            "total": len(mappings),
            "approved": sum(1 for m in mappings if m["provenance"] == PROVENANCE_APPROVED),
            "inferred_pending_review": sum(1 for m in mappings if m["provenance"] == PROVENANCE_INFERRED),
            "unmapped": sum(1 for m in mappings if m["provenance"] == PROVENANCE_UNMAPPED),
            "conflict": sum(1 for m in mappings if m["provenance"] == PROVENANCE_CONFLICT),
        },
    }


__all__ = [
    "PROVENANCE_APPROVED",
    "PROVENANCE_CONFLICT",
    "PROVENANCE_INFERRED",
    "PROVENANCE_UNMAPPED",
    "TAXONOMY_MAPPING_VERSION",
    "build_taxonomy_mappings",
]
