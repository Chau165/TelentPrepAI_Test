"""Quiz block – delegates to the existing question generation coordinator."""

from __future__ import annotations

import hashlib
import logging
import re
from typing import Any

from ..integrity import quiz_status
from ..models import BlockType, SourceAnchor
from .base import BlockContext, BlockGenerator, GenerationFailure

logger = logging.getLogger(__name__)


class QuizGenerator(BlockGenerator):
    block_type = BlockType.QUIZ

    async def _generate(
        self, ctx: BlockContext
    ) -> tuple[dict[str, Any], list[SourceAnchor], dict[str, Any]]:
        params = ctx.block.params
        chapter_title = params.get("chapter_title", ctx.chapter.title)
        chapter_summary = params.get("chapter_summary", ctx.chapter.summary)
        objectives = params.get("objectives") or ctx.chapter.learning_objectives
        num_questions = max(1, min(8, int(params.get("num_questions") or 3)))
        difficulty = str(params.get("difficulty") or "medium")
        question_type = str(params.get("question_type") or "")

        recovery_hint = str(ctx.recovery_hint or params.get("_recovery_hint") or "").strip()
        original_payload = ctx.recovery_original_payload
        if (
            recovery_hint
            and isinstance(original_payload, dict)
            and isinstance(original_payload.get("questions"), list)
            and original_payload.get("questions")
        ):
            return await self._repair_preserving(ctx, original_payload, recovery_hint)

        topic = chapter_title.strip() or ctx.book_id
        # Fold chapter context directly into the topic so the planner sees
        # it without needing a separate "preference" channel.
        extra_context = "; ".join(filter(None, [chapter_summary, *objectives]))
        if extra_context:
            topic = f"{topic}\n\n[Chapter context: {extra_context}]"

        # ── Hợp đồng source-first cho quiz ─────────────────────────────
        # Bài tập gốc được giao cho chương phải xuất hiện nguyên dữ kiện,
        # toàn bộ đầu ra yêu cầu và đơn vị (ví dụ cả kWh lẫn J). Đây là yêu
        # cầu bảo toàn, không phải gợi ý chủ đề. Ví dụ có lời giải thuộc khối
        # section (cổng bao phủ toàn sách vẫn kiểm tra), không bắt quiz gánh.
        # Đường xác định: dựng câu hỏi bảo toàn nguyên văn bài gốc + đáp án
        # gốc ghép theo nhãn. LLM tự do đã được chứng minh là không giữ trọn
        # dữ kiện/đầu ra dù đã nhúng yêu cầu vào topic (xem kiểm toán), nên
        # khối quiz có bài bắt buộc không đi qua đường tự do nữa.
        all_required = self._required_source_items(ctx)
        if all_required:
            pairs = [(item, self._paired_answer(ctx, item)) for item in all_required]
            owner_map = dict((ctx.chapter.__pydantic_extra__ or {}).get("item_owners") or {})
            built = self._source_preserving_questions(
                pairs,
                num_questions,
                ctx.block.id,
                book_id=ctx.book_id,
                page_id=ctx.page.id,
                chapter_id=ctx.chapter.id,
                owner_map=owner_map,
                reuse_map=ctx.block.params.get("reuse_map") if isinstance(ctx.block.params.get("reuse_map"), dict) else None,
            )
            if built is not None:
                questions, selected = built
                if quiz_status(questions, len(questions)) != "INVALID":
                    # Số câu thực tế bằng số bài gốc được bảo toàn; ghi lại vào
                    # params để payload_status ở cổng cuối đối chiếu đúng.
                    ctx.block.params["num_questions"] = len(questions)
                    ctx.block.params["requested_num_questions"] = num_questions
                    from ..source_manifest import anchor_for_item

                    return (
                        {"questions": questions, "topic": topic},
                        [SourceAnchor(**anchor_for_item(item)) for item in selected][:4],
                        {
                            "academic_status": "NEEDS_REVIEW",
                            "deterministic_source_quiz": True,
                            "completed": len(questions),
                            "failed": 0,
                            "kb": ctx.primary_kb,
                            "source_item_ids": [item.get("id", "") for item in selected],
                        },
                    )

        required_items = self._required_source_items(ctx, limit=num_questions)
        if required_items:
            lines = [
                "Preserve these REQUIRED source exercises exactly (all givens, "
                "ALL requested outputs and units; if both kWh and J are asked, "
                "give BOTH; if equivalent resistance and current are asked, give BOTH):"
            ]
            for item in required_items:
                lines.append(f"- {item.get('quote', '')}")
            topic = topic + "\n\n" + "\n".join(lines)
        # Also inject any chapter-assigned source items into the LLM prompt so
        # AI practice questions are self-contained and never miss givens.
        if not required_items and ctx.exploration and getattr(ctx.exploration, "source_manifests", None):
            from .section import build_obligation_context

            ob_text, _ = build_obligation_context(
                list(ctx.block.params.get("source_item_ids") or []),
                list(ctx.exploration.source_manifests or []),
                max_chars=2400,
            )
            if ob_text:
                topic = (
                    topic
                    + "\n\n[Source context — every generated question MUST be self-contained with all concrete numbers/equations needed to solve it; never refer to 'bài C' or 'dữ kiện trên' without repeating them]\n"
                    + ob_text
                )
        recovery_hint = str(ctx.block.params.get("_recovery_hint") or "").strip()
        if recovery_hint:
            topic = f"{topic}\n\n[Recovery constraint] {recovery_hint}"
        question_types = [question_type] if question_type else []

        # Straight to QuestionPipeline. AgentCoordinator is a documented legacy
        # facade ("New code should prefer ... QuestionPipeline directly") kept
        # for older WebSocket routes, and going through it cost us something
        # real: it builds a throwaway StreamBus, so every progress event from
        # the slowest block in the book was discarded. Publishing to the book's
        # own stream means the reader sees the quiz being written.
        try:
            from deeptutor.agents.question.pipeline import QuestionPipeline
            from deeptutor.core.context import UnifiedContext

            from ..event_hub import get_book_bus

            # Mirrors the facade's `_active_kb_name`: no KB when RAG is off.
            effective_kb = ctx.primary_kb if (ctx.rag_enabled and ctx.primary_kb) else None
            pipeline = QuestionPipeline(language=ctx.language, kb_name=effective_kb)
            result = await pipeline.run(
                context=UnifiedContext(
                    session_id=f"book-{ctx.book_id}",
                    user_message=topic,
                    active_capability="deep_question",
                    knowledge_bases=[effective_kb] if effective_kb else [],
                    language=ctx.language,
                ),
                user_message=topic,
                num_questions=max(1, int(num_questions or 1)),
                difficulty=difficulty,
                question_types=question_types,
                stream=get_book_bus(ctx.book_id),
            )
            summary = dict(result.get("summary") or {})
        except Exception as exc:
            logger.warning(f"QuizGenerator failed: {exc}", exc_info=True)
            raise GenerationFailure(f"quiz generation failed: {exc}") from exc

        questions = self._extract_questions(
            summary,
            book_id=ctx.book_id,
            page_id=ctx.page.id,
            block_id=ctx.block.id,
            chapter_id=ctx.chapter.id,
        )
        if summary.get("failed") or quiz_status(questions, num_questions) == "INVALID":
            raise GenerationFailure("invalid_quiz: incomplete or invalid questions")

        # Cổng bao phủ nguồn: bài gốc bắt buộc giao cho chương phải được câu
        # hỏi bảo toàn trọn vẹn; thiếu một đầu ra là PARTIAL và bị từ chối.
        anchors: list[SourceAnchor] = []
        if required_items:
            from ..source_manifest import anchor_for_item, coverage_audit

            manifest_probe = {"items": required_items, "document_sha256": ""}
            candidates = [
                (f"q{idx}", " ".join(str(q.get(k, "")) for k in ("question", "correct_answer", "explanation")))
                for idx, q in enumerate(questions)
            ]
            audit = coverage_audit(manifest_probe, candidates)
            missing = [row for row in audit["rows"] if row["status"] not in ("EXACT", "SEMANTIC_EQUIVALENT")]
            if missing:
                labels = ", ".join(f"{r['kind']}-{r['label'] or r['item_id']}" for r in missing)
                raise GenerationFailure(
                    f"invalid_quiz: required source exercise not covered: {labels}")
            by_id = {item["id"]: item for item in required_items}
            for row in audit["rows"]:
                item = by_id.get(row["item_id"])
                if item:
                    anchors.append(SourceAnchor(**anchor_for_item(item)))
            # Gắn item nguồn vào từng câu khớp để chấm điểm/đối chiếu theo câu.
            for row in audit["rows"]:
                if row.get("pointer"):
                    idx = int(str(row["pointer"])[1:])
                    if 0 <= idx < len(questions):
                        questions[idx]["source_item_id"] = row["item_id"]
                        questions[idx]["source_item_ids"] = [row["item_id"]]
                        if isinstance(questions[idx].get("provenance"), dict):
                            questions[idx]["provenance"]["origin"] = "SOURCE_ADAPTED"

        # Independent grounding & self-containment gate for AI/adapted quizzes.
        from ..quiz_grounding import validate_quiz_block_grounding

        source_by_id = {str(item.get("id") or ""): item for item in required_items if item.get("id")}
        grounding = validate_quiz_block_grounding(
            questions,
            source_items_by_id=source_by_id,
            language=ctx.language,
        )
        if not grounding["valid"]:
            bad_reasons = [
                f"{r['question_id']}:{','.join(r['codes'])}"
                for r in grounding["question_results"]
                if not r["valid"]
            ]
            raise GenerationFailure(
                f"invalid_quiz: grounding validation failed ({'; '.join(bad_reasons[:4])})"
            )

        approved_skill_map = ctx.block.params.get("approved_skill_map") if isinstance(ctx.block.params.get("approved_skill_map"), dict) else {}
        for q in questions:
            sids = q.get("source_item_ids") or ([q["source_item_id"]] if q.get("source_item_id") else [])
            if sids and str(sids[0]) in approved_skill_map:
                real_skills = [str(s) for s in (approved_skill_map[str(sids[0])] or []) if s]
                q["primary_skill_ids"] = real_skills
                q["placement_skill_ids"] = real_skills

        return (
            {"questions": questions, "topic": topic},
            anchors[:4],
            {
                "academic_status": "NEEDS_REVIEW",
                "completed": summary.get("completed", 0),
                "failed": summary.get("failed", 0),
                "kb": ctx.primary_kb,
                "source_item_ids": [item.get("id", "") for item in required_items],
                "grounding_warnings": grounding["warnings"],
                "option_distribution": grounding["option_distribution"],
            },
        )

    async def _repair_preserving(
        self,
        ctx: BlockContext,
        original_payload: dict[str, Any],
        recovery_hint: str,
    ) -> tuple[dict[str, Any], list[SourceAnchor], dict[str, Any]]:
        """Perform a single localized, content-preserving repair on existing quiz questions."""
        import copy
        import json

        from ._llm_writer import llm_json
        from ..quiz_grounding import validate_quiz_block_grounding

        orig_questions = [q for q in (original_payload.get("questions") or []) if isinstance(q, dict)]
        editable = [
            {
                "index": idx,
                "question_id": str(q.get("question_id") or ""),
                "question": str(q.get("question") or ""),
                "question_type": str(q.get("question_type") or ""),
                "options": q.get("options") or {},
                "correct_answer": q.get("correct_answer"),
                "explanation": str(q.get("explanation") or ""),
            }
            for idx, q in enumerate(orig_questions)
        ]
        allow_bridge_edit = bool(ctx.block.params.get("_allow_bridge_edit"))
        adjacent_outline = ctx.block.params.get("_adjacent_outline") if allow_bridge_edit else None
        orig_json_obj: dict[str, Any] = {"questions": editable}
        bridge_rule = ""
        bridge_schema = ""
        if allow_bridge_edit:
            orig_json_obj["bridge_text"] = str(original_payload.get("bridge_text") or "")
            bridge_schema = ', "bridge_text": string'
            bridge_rule = (
                "5. Because bridge_text is explicitly targeted, you may revise ONLY bridge_text "
                "so it accurately describes the transition between the actual previous and next blocks "
                f"(adjacent outline: {json.dumps(adjacent_outline or {}, ensure_ascii=False)}). "
                "Keep bridge_text non-assertive and do NOT introduce unsupported factual claims.\n"
            )
        orig_json = json.dumps(orig_json_obj, ensure_ascii=False)
        system_prompt = (
            "You are performing a surgical academic repair on an existing quiz block. "
            "Output STRICT JSON: {\"questions\": [{\"index\": int, \"question_id\": string, "
            "\"question\": string, \"question_type\": string, \"options\": object, "
            "\"correct_answer\": string|boolean|number|array|object, \"explanation\": string}]"
            f"{bridge_schema}}}. "
            "RULES:\n"
            "1. Make the SMALLEST localized correction needed to satisfy the recovery constraint "
            "(for example removing a stray typo token or foreign-script word inside an explanation).\n"
            "2. Preserve EVERY question count, index, question_id, question, options, correct_answer, "
            "mathematical formula, number, and unrelated explanation VERBATIM. Do NOT rewrite, "
            "paraphrase, reorder, delete, or add questions.\n"
            "3. Never change correct_answer or options unless the recovery constraint explicitly "
            "identifies a mathematical/factual error, missing required criterion, duplicate answer/explanation, "
            "or an unresolved pipeline placeholder (such as [source-id]) in that answer or option.\n"
            "4. If the existing quiz already satisfies the recovery constraint, return it unchanged.\n"
            f"{bridge_rule}"
        )
        user_prompt = (
            f"[Recovery constraint]\n{recovery_hint}\n\n"
            f"[Authoritative original quiz JSON]\n{orig_json}\n\n"
            "Return the minimally updated JSON only."
        )
        data = await llm_json(
            user_prompt=user_prompt,
            system_prompt=system_prompt,
            max_tokens=min(6000, max(1600, int(len(orig_json) * 1.4))),
            temperature=0.0,
            language=ctx.language,
            expected_key="questions",
            reasoning_effort="none",
        )
        raw_items = data.get("questions") if isinstance(data, dict) else None
        if not isinstance(raw_items, list) or len(raw_items) != len(orig_questions):
            raise GenerationFailure("LLM returned invalid localized quiz repair (question count mismatch).")

        merged_questions: list[dict[str, Any]] = []
        for idx, orig_q in enumerate(orig_questions):
            item = next(
                (x for x in raw_items if isinstance(x, dict) and x.get("index") == idx),
                raw_items[idx] if idx < len(raw_items) and isinstance(raw_items[idx], dict) else None,
            )
            if not isinstance(item, dict):
                raise GenerationFailure("LLM returned invalid question entry during localized quiz repair.")
            entry = copy.deepcopy(orig_q)
            if str(item.get("question_id") or "") != str(orig_q.get("question_id") or ""):
                raise GenerationFailure("LLM altered question_id during localized quiz repair.")
            new_q = str(item.get("question") or "").strip()
            new_expl = str(item.get("explanation") or "").strip()
            new_ans = item.get("correct_answer")
            new_opts = item.get("options") if isinstance(item.get("options"), dict) else orig_q.get("options") or {}
            if not new_q or not new_expl or new_ans is None:
                raise GenerationFailure("LLM cleared required quiz field during localized repair.")
            stem_or_ans_changed = (
                new_q != str(orig_q.get("question") or "")
                or new_ans != orig_q.get("correct_answer")
            )
            entry["question"] = new_q
            entry["options"] = copy.deepcopy(new_opts)
            entry["correct_answer"] = copy.deepcopy(new_ans)
            entry["explanation"] = new_expl
            if stem_or_ans_changed:
                entry["content_hash"] = hashlib.sha256(
                    f"{ctx.book_id}|{ctx.chapter.id}|{new_q}|{new_ans}|localized-repair-v1".encode("utf-8")
                ).hexdigest()
            merged_questions.append(entry)

        if quiz_status(merged_questions, len(orig_questions)) == "INVALID":
            raise GenerationFailure("invalid_quiz: localized repair failed structural validation.")
        grounding = validate_quiz_block_grounding(merged_questions, language=ctx.language)
        if not grounding["valid"]:
            bad_reasons = [
                f"{r['question_id']}:{','.join(r['codes'])}"
                for r in grounding["question_results"]
                if not r["valid"]
            ]
            raise GenerationFailure(
                f"invalid_quiz: localized repair failed grounding validation ({'; '.join(bad_reasons[:4])})"
            )
        merged = copy.deepcopy(original_payload)
        merged["questions"] = merged_questions
        if allow_bridge_edit:
            new_bridge = str(data.get("bridge_text") or "").strip() if isinstance(data, dict) else ""
            if new_bridge:
                merged["bridge_text"] = new_bridge
        return merged, list(ctx.block.source_anchors or []), {"recovery_mode": "localized_preserving"}

    @staticmethod
    def _required_source_items(ctx: BlockContext, *, limit: int | None = None) -> list[dict[str, Any]]:
        manifests = list(getattr(ctx.exploration, "source_manifests", []) or []) if ctx.exploration else []
        wanted = [str(x) for x in (ctx.block.params.get("source_item_ids") or [])]
        if not wanted:
            # Chưa giao mục cho block: giữ hành vi cũ để không chặn sách không nguồn.
            return []
        items: list[dict[str, Any]] = []
        for manifest in manifests:
            for item in manifest.get("items", []):
                if item.get("kind") != "EXERCISE":
                    continue
                if item.get("id") in wanted:
                    items.append(item)
        items.sort(key=lambda i: (i.get("pdf_page") or 0, str(i.get("label") or "")))
        if limit is not None and len(items) > limit:
            # Một khối quiz chỉ có bấy nhiêu câu: lấy các bài đầu theo thứ tự
            # nguồn; cổng bao phủ toàn sách vẫn chặn nếu bài còn thiếu.
            items = items[:limit]
        return items

    @staticmethod
    def _paired_answer(ctx: BlockContext, item: dict[str, Any]) -> dict[str, Any] | None:
        manifests = list(getattr(ctx.exploration, "source_manifests", []) or []) if ctx.exploration else []
        label = str(item.get("label") or "")
        if not label:
            return None
        same_doc: dict[str, Any] | None = None
        for manifest in manifests:
            for candidate in manifest.get("items", []):
                if candidate.get("kind") == "ANSWER" and str(candidate.get("label") or "") == label:
                    if candidate.get("document_sha256") == item.get("document_sha256"):
                        return candidate
                    same_doc = same_doc or candidate
        return same_doc

    @staticmethod
    def _answer_text(answer_item: dict[str, Any]) -> str:
        text = str(answer_item.get("quote") or "").strip()
        text = re.sub(r"^Bài\s+(?:tập\s+)?[A-F]\s*[:—–-]\s*", "", text)
        label = str(answer_item.get("label") or "")
        if label and text.startswith(label + " "):
            text = text[len(label) + 1:]
        return text.strip()

    @staticmethod
    def _source_preserving_questions(
        pairs: list[tuple[dict[str, Any], dict[str, Any] | None]],
        num_questions: int,
        block_id: str,
        *,
        book_id: str = "",
        page_id: str = "",
        chapter_id: str = "",
        owner_map: dict[str, str] | None = None,
        reuse_map: dict[str, dict[str, str]] | None = None,
        generation_version: str = "source-preserving-v2",
    ) -> tuple[list[dict[str, Any]], list[dict[str, Any]]] | None:
        """Dựng câu hỏi từ bài gốc + đáp án gốc với định danh chuẩn, tách biệt instance."""
        if not pairs or any(answer is None for _item, answer in pairs):
            return None
        selected = list(pairs)
        if len(selected) > num_questions:
            start = int(hashlib.sha256(str(block_id or "").encode("utf-8")).hexdigest()[:8], 16) % len(selected)
            selected = [selected[(start + i) % len(selected)] for i in range(num_questions)]
        questions: list[dict[str, Any]] = []
        for idx, (item, answer) in enumerate(selected):
            ans = QuizGenerator._answer_text(answer or {})
            stem = str(item.get("quote") or "").strip()
            if not ans or not stem:
                return None
            item_id = str(item["id"])
            doc_sha = str(item.get("document_sha256") or "")
            primary_owner = (owner_map or {}).get(item_id) or str(item.get("primary_owner_chapter_id") or chapter_id or "")
            placement_ch = str(chapter_id or primary_owner)
            reuse_info = (reuse_map or {}).get(item_id) or {}
            if primary_owner and placement_ch and placement_ch != primary_owner:
                reuse_type = str(reuse_info.get("reuse_type") or "UNJUSTIFIED")
                reuse_reason = str(reuse_info.get("reuse_reason") or "")
            else:
                reuse_type = "PRIMARY"
                reuse_reason = ""
            content_hash = hashlib.sha256(
                f"{item_id}|{stem}|{ans}|{doc_sha}|{generation_version}".encode("utf-8")
            ).hexdigest()
            canonical_qid = f"q-{hashlib.sha256(f'{book_id}|{doc_sha}|{item_id}|{generation_version}'.encode('utf-8')).hexdigest()[:12]}"
            instance_id = f"qi-{hashlib.sha256(f'{book_id}|{page_id}|{block_id}|{canonical_qid}|{idx}'.encode('utf-8')).hexdigest()[:12]}"
            primary_skills = list(item.get("primary_skill_ids") or [])
            placement_skills = list(reuse_info.get("placement_skill_ids") or primary_skills)
            questions.append({
                "source_item_id": item_id,
                "source_item_ids": [item_id],
                "question_id": canonical_qid,
                "question_instance_id": instance_id,
                "primary_owner_chapter_id": primary_owner,
                "placement_chapter_id": placement_ch,
                "primary_skill_ids": primary_skills,
                "placement_skill_ids": placement_skills,
                "reuse_type": reuse_type,
                "reuse_reason": reuse_reason,
                "content_hash": content_hash,
                "generation_version": generation_version,
                "provenance": {
                    "origin": "SOURCE_EXACT",
                    "document_sha256": doc_sha,
                    "document_id": str(item.get("document_id") or ""),
                    "pdf_page": item.get("pdf_page"),
                    "span": item.get("span"),
                    "chunk_id": str(item.get("chunk_id") or ""),
                    "answer_item_id": str((answer or {}).get("id") or ""),
                    "verification_status": "UNVERIFIED",
                },
                "question": stem,
                "question_type": "written",
                "options": {},
                "correct_answer": ans,
                "explanation": ans,
                "difficulty": "medium",
                "concentration": str(item.get("kind") or ""),
            })
        return questions, [item for item, _answer in selected]

    @staticmethod
    def _extract_questions(
        summary: dict[str, Any],
        *,
        book_id: str = "",
        page_id: str = "",
        block_id: str = "",
        chapter_id: str = "",
        generation_version: str = "ai-pipeline-v2",
    ) -> list[dict[str, Any]]:
        results = summary.get("results") or []
        if not isinstance(results, list):
            return []
        out: list[dict[str, Any]] = []
        for idx, item in enumerate(results):
            if not isinstance(item, dict):
                continue
            # The legacy facade derived `success` from the absence of an error
            # before handing the summary over; reading the pipeline directly,
            # we apply the same rule here.
            if "success" in item:
                if not item["success"]:
                    continue
            else:
                meta = item.get("metadata") if isinstance(item.get("metadata"), dict) else {}
                if meta.get("error"):
                    continue
            qa = item.get("qa_pair") or {}
            if not isinstance(qa, dict):
                continue
            orig_qid = str(qa.get("question_id") or f"q_{idx + 1}").strip()
            stem = str(qa.get("question") or "")
            ans = str(qa.get("correct_answer") or "")
            content_hash = hashlib.sha256(
                f"{book_id}|{chapter_id}|{stem}|{ans}|{generation_version}".encode("utf-8")
            ).hexdigest()
            scoped_qid = (
                f"q-{hashlib.sha256(f'{book_id}|{page_id}|{block_id}|{orig_qid}|{idx}|{content_hash}'.encode('utf-8')).hexdigest()[:12]}"
                if (book_id or page_id or block_id)
                else orig_qid
            )
            instance_id = f"qi-{hashlib.sha256(f'{book_id}|{page_id}|{block_id}|{scoped_qid}|{idx}'.encode('utf-8')).hexdigest()[:12]}"
            out.append(
                {
                    "question_id": scoped_qid,
                    "question_instance_id": instance_id,
                    "primary_owner_chapter_id": chapter_id,
                    "placement_chapter_id": chapter_id,
                    "primary_skill_ids": [],
                    "placement_skill_ids": [],
                    "reuse_type": "PRIMARY",
                    "reuse_reason": "",
                    "content_hash": content_hash,
                    "generation_version": generation_version,
                    "provenance": {
                        "origin": "AI_ADDED",
                        "original_question_id": orig_qid,
                        "verification_status": "UNVERIFIED",
                    },
                    "question": qa.get("question", ""),
                    "question_type": qa.get("question_type", ""),
                    "options": qa.get("options") or {},
                    "correct_answer": qa.get("correct_answer", ""),
                    "explanation": qa.get("explanation", ""),
                    "difficulty": qa.get("difficulty", ""),
                    "concentration": qa.get("concentration", ""),
                }
            )
        return out


__all__ = ["QuizGenerator"]
