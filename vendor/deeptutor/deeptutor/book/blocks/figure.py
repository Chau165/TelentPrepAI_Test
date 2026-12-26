"""Figure block – static visual figure (svg / chartjs / mermaid).

Wraps :class:`deeptutor.agents.visualize.pipeline.VisualizePipeline` with
``render_mode="figure"`` so the LLM picks the best static rendering for the
chapter, but never falls back to interactive HTML (handled by the
``interactive`` block type).

Like the chat capability, the draft is checked by the deterministic local
``validate_visualization``; only on failure do we spend one targeted repair
call. If the code still fails after repair we raise ``GenerationFailure`` so
the book engine can retry, instead of baking a broken figure into the book.
"""

from __future__ import annotations

import logging
import re
from decimal import Decimal
from typing import Any

from deeptutor.services.keypool import primary_api_key

from ..models import BlockType, SourceAnchor
from ._prompts import get_book_prompt, load_book_prompts
from .base import BlockContext, BlockGenerator, GenerationFailure

logger = logging.getLogger(__name__)


def _parabola_table(focus: str) -> str | None:
    """Plot only an explicit y=ax² and a symmetric, consecutive integer table."""
    text = focus.replace("−", "-")
    # A plot brief can describe the vertex instead of spelling out a table.
    # Use a bounded symmetric table for an unambiguous pure y=ax² formula.
    formulas = re.findall(r"\by\s*=\s*(-?\d{1,3}(?:[.,]\d{1,3})?)\s*x(?:²|\^2)(?!\s*[+\-\d])", text, re.I)
    if len(set(formulas)) == 1 and not re.search(r"\bavec\b|\bvới\s+x\s*=", text, re.I):
        text = f"y = {formulas[0]}x² với x = -2, -1, 0, 1, 2"
    if len(re.findall(r"\by\s*=", text, re.I)) != 1:
        return None
    match = re.search(
        r"\by\s*=\s*(-?\d{1,3}(?:[.,]\d{1,3})?)\s*x(?:²|\^2)\s+với\s+x\s*=\s*"
        r"(-?\d(?:,\s+-?\d){2,8})(?=\s*(?:;|$|\.$))", text, re.I)
    if not match:
        return None
    a = Decimal(match[1].replace(",", "."))
    xs = [int(x) for x in match[2].split(",")]
    radius = len(xs) // 2
    if not a or xs != list(range(-radius, radius + 1)):
        return None
    # One affine mapping for table, axes, curve and point markers. For a
    # quadratic Bezier, midpoint = (start + 2*control + end)/4.
    origin = 364 if a > 0 else 140
    rise = 200 if a > 0 else -200
    end = origin - rise
    elements = [
        f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 700 420" data-quadratic="{a},350,{origin},{260/radius},{rise/(float(a)*radius*radius)}">',
        '<g font-size="15" text-anchor="middle" fill="currentColor">',
        f'<text x="350" y="24">y = {match[1]}x²</text>',
        '<text x="36" y="56">x</text><text x="36" y="82">y</text>',
        f'<path data-role="axes" d="M52 {origin}H660 M350 110V390" stroke="currentColor" fill="none"/>',
        f'<text x="674" y="{origin+5}">x</text><text x="350" y="104">y</text>',
        f'<text x="334" y="{origin+17}">O</text>',
        f'<path data-role="quadratic-curve" d="M90 {end} Q350 {origin+rise} 610 {end}" stroke="#2463bd" stroke-width="3" fill="none"/>',
    ]
    for x in xs:
        px = 350 + 260*x/radius
        py = origin - rise*(x/radius)**2
        y = format(a*x*x, "f").replace(".", ",")
        elements.extend([
            f'<text x="{px:g}" y="56">{x}</text><text x="{px:g}" y="82">{y}</text>',
            f'<circle cx="{px:g}" cy="{py:g}" r="4" fill="#b54708"/>',
        ])
        if x:
            elements.append(f'<text x="{px:g}" y="{py-12}">({x}; {y})</text>')
    return "".join(elements) + "</g></svg>"


class FigureGenerator(BlockGenerator):
    block_type = BlockType.FIGURE

    async def _generate(
        self, ctx: BlockContext
    ) -> tuple[dict[str, Any], list[SourceAnchor], dict[str, Any]]:
        params = ctx.block.params
        chapter_title = params.get("chapter_title", ctx.chapter.title)
        chapter_summary = params.get("chapter_summary", ctx.chapter.summary)
        objectives = params.get("objectives") or ctx.chapter.learning_objectives
        variant = str(params.get("variant") or "diagram")
        focus = str(params.get("focus") or "")
        plot = _parabola_table(focus)
        if plot:
            from ..parabola_integrity import check_parabola_svg
            if not check_parabola_svg(plot):
                raise GenerationFailure("Invalid quadratic coordinates")
            from deeptutor.agents.visualize.utils import validate_visualization
            from ..integrity import interactive_safety

            valid, error = validate_visualization(plot, "svg")
            safe, reasons = interactive_safety(plot, "svg")
            if not valid or not safe:
                raise GenerationFailure(f"Invalid plotted SVG: {error or reasons}")
            return ({"render_type": "svg", "code": {"language": "svg", "content": plot},
                     "description": focus, "chart_type": "parabola"}, [],
                    {"academic_status": "NEEDS_REVIEW", "plot_method": "quadratic_table"})
        prompts = load_book_prompts("figure", ctx.language)

        history_lines: list[str] = []
        if chapter_summary:
            history_lines.append(
                get_book_prompt(prompts, "context_summary")
                .strip()
                .format(chapter_summary=chapter_summary)
            )
        if objectives:
            history_lines.append(get_book_prompt(prompts, "context_objectives").strip())
            for obj in objectives:
                history_lines.append(f"- {obj}")
        history_context = "\n".join(history_lines)

        focus_clause = (
            get_book_prompt(prompts, "focus_clause").rstrip().format(focus=focus) if focus else ""
        )
        user_input = (
            get_book_prompt(prompts, "brief")
            .strip()
            .format(
                variant=variant,
                chapter_title=chapter_title,
                focus_clause=focus_clause,
            )
        )

        try:
            from deeptutor.agents.visualize.models import ReviewResult
            from deeptutor.agents.visualize.pipeline import VisualizePipeline
            from deeptutor.agents.visualize.utils import validate_visualization
            from deeptutor.services.llm.config import get_llm_config

            llm_config = get_llm_config()
            pipeline = VisualizePipeline(
                api_key=primary_api_key(llm_config.api_key),
                base_url=llm_config.base_url,
                api_version=llm_config.api_version,
                language=ctx.language,
            )
            analysis = await pipeline.run_analysis(
                user_input=user_input,
                history_context=history_context,
                render_mode="figure",
            )
            code = await pipeline.run_code_generation(
                user_input=user_input,
                history_context=history_context,
                analysis=analysis,
            )
            ok, validation_error = validate_visualization(code, analysis.render_type)
            if ok:
                review = ReviewResult(
                    optimized_code=code,
                    changed=False,
                    review_notes="Passed local validation.",
                )
            else:
                review = await pipeline.run_repair(
                    user_input=user_input,
                    analysis=analysis,
                    code=code,
                    error=validation_error,
                )
        except Exception as exc:
            logger.warning(f"FigureGenerator failed: {exc}", exc_info=True)
            raise GenerationFailure(f"figure generation failed: {exc}") from exc

        final_code = review.optimized_code or code
        render_type = analysis.render_type
        final_ok, residual_error = validate_visualization(final_code, render_type)
        if not final_ok:
            raise GenerationFailure(f"figure failed validation after repair: {residual_error}")

        from ..integrity import interactive_safety

        safe, reasons = interactive_safety(final_code, render_type)
        if not safe:
            raise GenerationFailure(
                "unsafe figure payload: " + "; ".join(reasons[:3]))
        lang_tag = {
            "svg": "svg",
            "mermaid": "mermaid",
            "chartjs": "javascript",
        }.get(render_type, "svg")

        return (
            {
                "render_type": render_type,
                "code": {"language": lang_tag, "content": final_code},
                "description": analysis.description,
                "chart_type": analysis.chart_type,
            },
            [],
            {
                "review_changed": review.changed,
                "review_notes": review.review_notes,
                "academic_status": "NEEDS_REVIEW",
            },
        )


__all__ = ["FigureGenerator"]
