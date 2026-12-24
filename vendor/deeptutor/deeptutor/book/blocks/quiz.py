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
            built = self._source_preserving_questions(pairs, num_questions, ctx.block.id)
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

        questions = self._extract_questions(summary)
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
                        questions[idx]["source_item_ids"] = [row["item_id"]]

        return (
            {"questions": questions, "topic": topic},
            anchors[:4],
            {
                "academic_status": "NEEDS_REVIEW",
                "completed": summary.get("completed", 0),
                "failed": summary.get("failed", 0),
                "kb": ctx.primary_kb,
                "source_item_ids": [item.get("id", "") for item in required_items],
            },
        )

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
    ) -> tuple[list[dict[str, Any]], list[dict[str, Any]]] | None:
        """Dựng câu hỏi từ bài gốc + đáp án gốc; None nếu thiếu đáp án bất kỳ bài nào."""
        if not pairs or any(answer is None for _item, answer in pairs):
            return None
        selected = list(pairs)
        if len(selected) > num_questions:
            start = int(hashlib.sha256(str(block_id or "").encode("utf-8")).hexdigest()[:8], 16) % len(selected)
            selected = [selected[(start + i) % len(selected)] for i in range(num_questions)]
        questions: list[dict[str, Any]] = []
        for item, answer in selected:
            ans = QuizGenerator._answer_text(answer or {})
            if not ans or not str(item.get("quote") or "").strip():
                return None
            questions.append({
                "question_id": f"{item['id']}-q",
                "question": str(item.get("quote") or "").strip(),
                "question_type": "written",
                "options": {},
                "correct_answer": ans,
                "explanation": ans,
                "difficulty": "medium",
                "concentration": str(item.get("kind") or ""),
                "source_item_ids": [item["id"]],
            })
        return questions, [item for item, _answer in selected]

    @staticmethod
    def _extract_questions(summary: dict[str, Any]) -> list[dict[str, Any]]:
        results = summary.get("results") or []
        if not isinstance(results, list):
            return []
        out: list[dict[str, Any]] = []
        for item in results:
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
            out.append(
                {
                    "question_id": qa.get("question_id", ""),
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
