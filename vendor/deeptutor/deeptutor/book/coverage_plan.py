"""Source Coverage Plan (P0-A) — durable, versioned obligation ledger before page generation.

Separates lesson exposition obligations from student-assessable quiz obligations,
parses atomic subparts, enforces one canonical owner per EXERCISE, and compares
actual generated blocks against every obligation without trusting LLM claims.
"""
from __future__ import annotations

import hashlib
import json
import re
from typing import Any, Iterable

from .source_manifest import distinctive_tokens, norm_match, required_tokens, instructional_topic, required_topics, teaches_topic

COVERAGE_PLAN_VERSION = "source-coverage-plan-v1"

_SUBPART_SPLIT_RE = re.compile(r"(?=\(\s*[a-d]\s*\))")
_SENTENCE_SPLIT_RE = re.compile(r"(?<=[.!?])\s+(?=[A-ZÀ-ỸĐ])")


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
    raw = " ".join(str(quote or "").split())
    if not raw:
        return []
    if kind == "EXERCISE":
        # Check explicit (a), (b), (c)... subparts first
        if re.search(r"\(\s*a\s*\)", raw) and re.search(r"\(\s*b\s*\)", raw):
            parts = [p.strip() for p in _SUBPART_SPLIT_RE.split(raw) if p.strip()]
            return parts if len(parts) >= 2 else [raw]
        # Check multi-output prompt: "Tính X và Y"
        m = re.search(r"(Tính\s+[^.;?!]+\s+và\s+[^.;?!]+)", raw, re.I)
        if m:
            return [raw, m.group(1).strip()]
        return [raw]
    if kind == "WORKED_EXAMPLE":
        # Existing v2 manifests may end mid-row of the following process table.
        # Keep the original span and tokens; the table header isn't a worked assertion.
        raw = re.split(r"(?<=[.!?])\s+Quy trình mô hình hóa\s+Bước\s+Thao tác\s+1\b", raw, maxsplit=1)[0]
        # Split distinct worked assertions (e.g. "Điểm M(2;2) ... Điểm N(2;3) ...")
        sents = [s.strip() for s in _SENTENCE_SPLIT_RE.split(raw) if s.strip()]
        return sents if len(sents) >= 2 else [raw]
    return [raw]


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
            subparts = parse_atomic_subparts(str(item.get("quote") or ""), kind)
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
    t = norm_match(token)
    if not t:
        return True
    if t in haystack_norm:
        return True
    # Allow equivalent multiplication symbol normalization (·, *, ×)
    t_mul = t.replace("×", "*").replace("·", "*")
    h_mul = haystack_norm.replace("×", "*").replace("·", "*")
    if t_mul in h_mul:
        return True
    # Allow bare decimal/comma equivalence already handled by norm_match
    return False


def _filter_need_tokens(tokens: Iterable[str]) -> list[str]:
    cleaned: list[str] = []
    for raw in tokens or []:
        t = str(raw or "").strip()
        if t.count("=") > 1 and re.search(r",[a-z][a-z0-9_]*=", t):
            for assignment in re.split(r",(?=[a-z][a-z0-9_]*=)", t):
                if 2 <= len(assignment) <= 44 and assignment.count("=") == 1:
                    cleaned.append(assignment)
            continue
        if 2 <= len(t) <= 44 and t.count("=") <= 1 and ":" not in t:
            cleaned.append(t)
    return list(dict.fromkeys(cleaned))


def _check_subpart_tokens(subpart: str, haystack_norm: str) -> tuple[bool, list[str]]:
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
            return not missing, missing
        # Long equality chains were filtered by the single-equality token limit.
        # Compare every complete chain with presentation-only TeX removed.
        if subpart.count("=") > 1:
            chains = [t for t in distinctive_tokens(subpart) if t.count("=") > 1]
            if chains:
                canonical = lambda s: re.sub(r"[\\${}_]", "", norm_match(s)).replace("×", "*").replace("·", "*")
                missing = [t for t in chains if canonical(t) not in canonical(haystack_norm)]
                return not missing, missing
        s_norm = norm_match(subpart)
        return (len(s_norm) >= 12 and s_norm[:40] in haystack_norm), []
    missing = [t for t in tokens if not _token_present(t, haystack_norm)]
    return not missing, missing


def audit_obligations(plan: dict[str, Any], pages: Iterable[Any]) -> dict[str, Any]:
    """Audit generated pages/blocks against every obligation in *plan*.

    Statuses: EXACT, EQUIVALENT_VERIFIED, PARTIAL, MISSING, INCORRECT, UNVERIFIED.
    A quiz obligation for an EXERCISE is ONLY satisfied by an actual quiz block
    containing a question linked to that source_item_id — lesson prose is never enough.
    """
    page_list = list(pages or [])
    chapter_by_page = {_page_field(p, "id"): _page_field(p, "chapter_id") for p in page_list}
    all_block_texts: list[tuple[str, str, str, str]] = []  # (page_id, block_id, block_type, norm_text)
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
            blob = json.dumps(payload, ensure_ascii=False, default=str)
            # Inline TeX delimiters and spacing are presentation, not arithmetic
            # parentheses. Preserve the latter when comparing worked assertions.
            prose = re.sub(r"\\{1,2}(?:[()]|(?= ))", "", blob)
            all_block_texts.append((pid, bid, btype, norm_match(prose)))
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

        # Exposition obligation: inspect non-quiz (or all) blocks, requiring ALL subparts.
        texts = all_block_texts
        if owned:
            texts = [row for row in texts if chapter_by_page.get(row[0]) == ob["owner_chapter_id"]
                     and row[2] in {"section", "text", "example"}]
        combined_norm = " ".join(txt for _p, _b, _t, txt in texts)
        quote_norm = norm_match(ob.get("quote") or "")
        needed = _filter_need_tokens(ob.get("required_tokens") or [])
        subparts = ob.get("subparts") or []
        best_ptr = ""
        best_hits = -1
        for pid, bid, _bt, txt in texts:
            hits = sum(1 for t in needed if _token_present(t, txt))
            if hits > best_hits:
                best_hits = hits
                best_ptr = f"{pid}/{bid}"

        if quote_norm and len(quote_norm) >= 16 and quote_norm in combined_norm:
            status = "EXACT"
            reason = "QUOTE_MATCHED"
            missing_tokens: list[str] = []
        else:
            missing_subpart_tokens: list[str] = []
            subparts_ok = 0
            for sp in subparts:
                ok, miss = _check_subpart_tokens(sp, combined_norm)
                if ok:
                    subparts_ok += 1
                else:
                    missing_subpart_tokens.extend(miss)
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
            "method": "deterministic_subpart_token_check",
            "missing_tokens": missing_tokens,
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
