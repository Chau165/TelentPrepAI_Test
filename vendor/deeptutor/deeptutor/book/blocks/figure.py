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

import json
import logging
import re
from decimal import Decimal
from typing import Any

from deeptutor.services.keypool import primary_api_key

from ..models import BlockType, SourceAnchor
from ._prompts import get_book_prompt, load_book_prompts
from .base import BlockContext, BlockGenerator, GenerationFailure

logger = logging.getLogger(__name__)


_ALLOWED_SVG_TAGS = {
    "svg", "g", "line", "rect", "circle", "ellipse", "polyline", "polygon", "path", "text", "title"
}
_ALLOWED_SVG_ATTRS = {
    "xmlns", "viewBox", "width", "height", "x", "y", "x1", "x2", "y1", "y2",
    "cx", "cy", "r", "rx", "ry", "points", "d", "fill", "stroke", "stroke-width",
    "font-size", "text-anchor", "opacity",
}
_SAFE_STATIC_SVG_RULES = (
    "STRICT SAFE STATIC SVG REQUIREMENTS (when rendering as svg):\n"
    "1. Use ONLY these SVG elements: svg, g, line, rect, circle, ellipse, polyline, polygon, path, text, title.\n"
    "2. Use ONLY these attributes: xmlns, viewBox, width, height, x, y, x1, x2, y1, y2, cx, cy, r, rx, ry, "
    "points, d, fill, stroke, stroke-width, font-size, text-anchor, opacity.\n"
    "3. NO <defs>, <marker>, <style>, <foreignObject>, NO class/id/marker-end/marker-start/font-weight, "
    "NO XML entities (&gt;, &lt;, &amp;). Inline fill/stroke/stroke-width directly on elements; "
    "draw arrowheads as small plain <polygon> triangles; use literal '>' or Vietnamese words instead of entities."
)


def _safe_static_svg_error(svg_code: str) -> str:
    """Reject SVG features blocked by TalentPrep's strict safe static SVG allowlist."""
    import xml.etree.ElementTree as ET

    if "<!" in svg_code or "<?" in svg_code or "&" in svg_code:
        return (
            "Static book SVG must not contain XML/HTML entities (&gt;, &lt;, &amp;), "
            "declarations, or processing instructions; use literal '>' or Vietnamese words."
        )
    try:
        root = ET.fromstring(svg_code)
    except ET.ParseError as exc:
        return f"SVG is not well-formed XML: {exc}"
    root_tag = root.tag.split("}")[-1]
    if root_tag != "svg":
        return f"Root element must be <svg>, found <{root_tag}>."
    for el in root.iter():
        tag = el.tag.split("}")[-1]
        if tag not in _ALLOWED_SVG_TAGS:
            return (
                f"Static book SVG must NOT use <{tag}> (e.g. <defs>, <marker>, <style>, <foreignObject>); "
                "use inline fill/stroke/stroke-width attributes and plain <path>/<polygon> arrows."
            )
        for attr, val in el.attrib.items():
            name = attr.split("}")[-1]
            if name == "xmlns":
                continue
            if tag == "svg" and name == "data-quadratic" and re.fullmatch(r"-?\d+(?:\.\d+)?(?:,\s*-?\d+(?:\.\d+)?){4}", str(val)):
                continue
            if tag == "path" and name == "data-role" and str(val) in {"axes", "quadratic-curve"}:
                continue
            if name not in _ALLOWED_SVG_ATTRS:
                return (
                    f"Static book SVG must NOT use attribute '{name}' (e.g. class, id, marker-end); "
                    f"allowed attributes: {', '.join(sorted(_ALLOWED_SVG_ATTRS - {'xmlns'}))}."
                )
            if not re.fullmatch(r"[\w#.,+\s%-]+", str(val)):
                return f"Static book SVG attribute '{name}' contains unsupported characters."
    return ""


def _parabola_table(focus: str) -> str | None:
    """Plot only an explicit y=ax² and a symmetric, consecutive integer table."""
    text = focus.replace("−", "-")
    # A plot brief can describe the vertex instead of spelling out a table.
    # Use a bounded symmetric table for an unambiguous pure y=ax² formula.
    formulas = re.findall(r"\by\s*=\s*(-?\d{1,3}(?:[.,]\d{1,3})?)\s*x(?:²|\^2)(?!\s*[+\-\d])", text, re.I)
    if len(set(formulas)) == 1 and len(re.findall(r"\by\s*=", text, re.I)) == 1:
        x_match = re.search(
            r"\bx\s*=\s*(-?\d(?:,\s*-?\d){2,8})(?=\s*(?:[;,.)]|$))",
            text, re.I,
        )
        if x_match:
            normalized_xs = re.sub(r",\s*", ", ", x_match[1])
            text = f"y = {formulas[0]}x² với x = {normalized_xs}"
        elif not re.search(r"\bavec\b|\bvới\s+x\s*=", text, re.I):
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


def _symbolic_parabola_table(orig_svg: str) -> str | None:
    """Rebuild an unsafe symbolic y=ax² table+parabola SVG with exact quadratic Bezier geometry."""
    decoded = orig_svg.replace("&gt;", ">").replace("&lt;", "<").replace("−", "-")
    if not re.search(r"y\s*=\s*ax(?:²|\^2)", decoded, re.I):
        return None
    if not (re.search(r"\b4a\b", decoded) and re.search(r"O\s*\(\s*0\s*[;,]\s*0\s*\)", decoded) and re.search(r"-2", decoded)):
        return None
    pos = bool(re.search(r"\ba\s*>\s*0\b", decoded))
    neg = bool(re.search(r"\ba\s*<\s*0\b", decoded))
    if pos == neg:
        return None
    if pos:
        cond = "y = ax², a > 0"
        oy, end_y, ctrl_y, y1_pt = 290, 150, 430, 255
        y_axis_d, x_axis_y = "M550 310V78", 290
        y_arrow = "546,84 550,74 554,84"
        x_arrow = "692,286 702,290 692,294"
        y_lbl_y, x_lbl_y, o_lbl_y = 78, 280, 308
        formula_lbl_y, vertex_lbl_y = 112, 330
        pt_lbl_dy, pt1_lbl_dy = -12, -11
    else:
        cond = "y = ax², a nhỏ hơn 0"
        oy, end_y, ctrl_y, y1_pt = 110, 250, -30, 145
        y_axis_d, x_axis_y = "M550 78V310", 110
        y_arrow = "546,84 550,74 554,84"
        x_arrow = "692,106 702,110 692,114"
        y_lbl_y, x_lbl_y, o_lbl_y = 78, 100, 128
        formula_lbl_y, vertex_lbl_y = 292, 92
        pt_lbl_dy, pt1_lbl_dy = 22, 21
    return (
        '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 760 360">'
        '<g fill="#1f2937" font-size="16">'
        '<text x="40" y="34">Bảng giá trị</text>'
        f'<text x="40" y="58" font-size="13" fill="#4b5563">{cond}</text>'
        '</g>'
        '<g fill="none" stroke="#9ca3af" stroke-width="1">'
        '<rect x="40" y="82" width="300" height="48" rx="8" fill="#f8fafc"/>'
        '<rect x="40" y="130" width="300" height="48" rx="8" fill="#ffffff"/>'
        '<path d="M100 82V178 M160 82V178 M220 82V178 M280 82V178"/>'
        '<path d="M40 130H340"/>'
        '</g>'
        '<g fill="#1f2937" font-size="14" text-anchor="middle">'
        '<text x="70" y="111">x</text>'
        '<text x="130" y="111">−2</text>'
        '<text x="190" y="111">−1</text>'
        '<text x="250" y="111">0</text>'
        '<text x="310" y="111">1, 2</text>'
        '<text x="70" y="159">y</text>'
        '</g>'
        '<g fill="#6d28d9" font-size="14" text-anchor="middle">'
        '<text x="130" y="159">4a</text>'
        '<text x="190" y="159">a</text>'
        '<text x="250" y="159">0</text>'
        '<text x="310" y="159">a, 4a</text>'
        '</g>'
        '<text x="40" y="212" font-size="13" fill="#4b5563">x đối nhau cho y bằng nhau</text>'
        '<text x="400" y="34" font-size="16" fill="#1f2937">Đồ thị parabol</text>'
        '<text x="400" y="58" font-size="13" fill="#4b5563">Đối xứng qua trục Oy</text>'
        '<g stroke="#6b7280" stroke-width="1.5" fill="none">'
        f'<path d="{y_axis_d}"/>'
        f'<path d="M410 {x_axis_y}H696"/>'
        '</g>'
        '<g fill="#6b7280">'
        f'<polygon points="{y_arrow}"/>'
        f'<polygon points="{x_arrow}"/>'
        f'<text x="560" y="{y_lbl_y}" font-size="14">y</text>'
        f'<text x="690" y="{x_lbl_y}" font-size="14">x</text>'
        f'<text x="536" y="{o_lbl_y}" font-size="14">O</text>'
        '</g>'
        f'<path d="M440 {end_y} Q550 {ctrl_y} 660 {end_y}" fill="none" stroke="#0f766e" stroke-width="3"/>'
        f'<text x="607" y="{formula_lbl_y}" font-size="14" fill="#0f766e">y = ax²</text>'
        '<g fill="#6d28d9" font-size="13">'
        f'<circle cx="440" cy="{end_y}" r="5"/>'
        f'<circle cx="660" cy="{end_y}" r="5"/>'
        f'<circle cx="495" cy="{y1_pt}" r="5"/>'
        f'<circle cx="605" cy="{y1_pt}" r="5"/>'
        f'<text x="408" y="{end_y + pt_lbl_dy}">(−2; 4a)</text>'
        f'<text x="640" y="{end_y + pt_lbl_dy}">(2; 4a)</text>'
        f'<text x="442" y="{y1_pt + pt1_lbl_dy}">(−1; a)</text>'
        f'<text x="614" y="{y1_pt + pt1_lbl_dy}">(1; a)</text>'
        '</g>'
        f'<circle cx="550" cy="{oy}" r="5" fill="#6b7280"/>'
        f'<text x="506" y="{vertex_lbl_y}" font-size="13" fill="#6b7280">Đỉnh O(0; 0)</text>'
        '</svg>'
    )


def _strip_outer_fence(text: str) -> str:
    stripped = (text or "").strip()
    if stripped.startswith("```") and stripped.endswith("```"):
        lines = stripped.splitlines()
        if len(lines) >= 2:
            return "\n".join(lines[1:-1]).strip()
    return stripped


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
        recovery_hint = str(ctx.recovery_hint or params.get("_recovery_hint") or "").strip()
        original_payload = ctx.recovery_original_payload
        if (
            recovery_hint
            and isinstance(original_payload, dict)
            and str(original_payload.get("render_type") or "") in {"svg", "mermaid"}
            and isinstance(original_payload.get("code"), dict)
            and str(original_payload["code"].get("content") or "").strip()
        ):
            return await self._repair_preserving(ctx, original_payload, recovery_hint)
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
            + "\n\n"
            + _SAFE_STATIC_SVG_RULES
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
            if ok and analysis.render_type == "svg":
                svg_error = _safe_static_svg_error(code)
                if svg_error:
                    ok, validation_error = False, svg_error
            if ok:
                review = ReviewResult(
                    optimized_code=code,
                    changed=False,
                    review_notes="Passed local validation.",
                )
            else:
                if analysis.render_type == "svg" and _safe_static_svg_error(code):
                    repaired_svg = await self._repair_static_svg(
                        ctx, code, analysis.description, validation_error
                    )
                    review = ReviewResult(
                        optimized_code=repaired_svg,
                        changed=repaired_svg != code,
                        review_notes="Targeted safe static SVG allowlist repair.",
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
        if final_ok and render_type == "svg":
            svg_error = _safe_static_svg_error(final_code)
            if svg_error:
                final_ok, residual_error = False, svg_error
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

    async def _repair_static_svg(
        self,
        ctx: BlockContext,
        orig_svg: str,
        description: str,
        recovery_hint: str,
    ) -> str:
        """Ask the LLM for a surgical static SVG rewrite that obeys TalentPrep's strict allowlist."""
        import json

        from ._llm_writer import llm_json

        orig_json = json.dumps(
            {"svg": orig_svg, "description": description},
            ensure_ascii=False,
        )
        system_prompt = (
            "You are performing a surgical static SVG repair for a textbook figure. "
            "Output STRICT JSON: {\"svg\": string}. "
            "RULES:\n"
            + _SAFE_STATIC_SVG_RULES
            + "\n4. Preserve ALL educational content, table cells, axis labels, vertex labels, and coordinates verbatim.\n"
            "5. For a parabola y = ax² through vertex (ox, oy) and symmetric endpoints (ox - 2*sx, oy - h) and "
            "(ox + 2*sx, oy - h), use ONE quadratic Bezier curve: M (ox-2*sx) (oy-h) Q ox (oy+h) (ox+2*sx) (oy-h) "
            "so the curve passes EXACTLY through (ox, oy) and (ox ± sx, oy - h/4)."
        )
        user_prompt = (
            f"[Recovery constraint]\n{recovery_hint}\n\n"
            f"[Authoritative original SVG JSON]\n{orig_json}\n\n"
            "Return the repaired safe static SVG JSON only."
        )
        data = await llm_json(
            user_prompt=user_prompt,
            system_prompt=system_prompt,
            max_tokens=min(4000, max(1600, int(len(orig_json) * 1.5))),
            temperature=0.0,
            language=ctx.language,
            expected_key="svg",
            reasoning_effort="none",
        )
        return _strip_outer_fence(str((data or {}).get("svg") or "")) if isinstance(data, dict) else ""

    @staticmethod
    def _mermaid_syntax_error(code: str) -> str | None:
        text = (code or "").strip()
        if not text or len(text) > 64000:
            return "empty_or_oversized_mermaid"
        if re.search(r"(?i)<script|javascript:|onerror\s*=|onload\s*=|onclick\s*=|data:text/html", text):
            return "unsafe_mermaid_content"
        if not re.match(r"(?i)^(?:flowchart|graph)\s+(?:TD|TB|BT|RL|LR)\b", text):
            return "missing_mermaid_header"
        if re.search(r"(?m)--[->]\s*$|^\s*--[->]", text):
            return "dangling_mermaid_edge"
        stack: list[str] = []
        pairs = {"]": "[", "}": "{", ")": "("}
        in_quote = False
        for i, ch in enumerate(text):
            if ch == '"' and (i == 0 or text[i - 1] != "\\"):
                in_quote = not in_quote
                continue
            if in_quote:
                continue
            if ch in "[{(":
                stack.append(ch)
            elif ch in "]})":
                if not stack or stack.pop() != pairs[ch]:
                    return "unbalanced_mermaid_bracket"
        if in_quote:
            return "unclosed_mermaid_quote"
        if stack:
            return "unbalanced_mermaid_bracket"
        if not re.search(r"-->|--[^->\r\n]+-->", text):
            return "no_directed_mermaid_edges"
        return None

    async def _repair_mermaid(
        self,
        ctx: BlockContext,
        orig_mermaid: str,
        description: str,
        recovery_hint: str,
    ) -> str:
        """Ask the LLM for a surgical Mermaid repair preserving legitimate diagram content."""
        from ._llm_writer import llm_json

        orig_json = json.dumps({"description": description, "mermaid": orig_mermaid}, ensure_ascii=False)
        system_prompt = (
            "You are performing a surgical academic repair on an existing Mermaid flowchart diagram. "
            "Output STRICT JSON: {\"mermaid\": \"flowchart TD\\n...\"}. "
            "RULES:\n"
            "1. Keep valid Mermaid flowchart/graph TD|TB|BT|RL|LR syntax. NEVER output SVG or HTML scripts.\n"
            "2. Make the SMALLEST localized change needed to fix the academic logic/condition defect in the recovery constraint.\n"
            "3. Preserve all valid educational labels, formulas, examples, style/classDef lines, and node meanings.\n"
            "4. Quote any node label containing special characters or math symbols (=, <, >, ≠, ≥, ≤, /, (, ), ;, :). "
            "Do NOT leave dangling edges or unbalanced brackets.\n"
            "5. If the constraint mentions no real roots (Δ < 0 / Không có nghiệm thực), route it directly to finish/Kết thúc — never to substitute/check roots.\n"
            "6. If the constraint mentions Viète/two roots or derived power formulas, explicitly add the required applicability condition (Δ ≥ 0 or điện trở ohmic / thuần trở)."
        )
        user_prompt = (
            f"[Recovery constraint]\n{recovery_hint}\n\n"
            f"[Authoritative original Mermaid diagram JSON]\n{orig_json}\n\n"
            "Return JSON with the minimally corrected Mermaid code only."
        )
        data = await llm_json(
            user_prompt=user_prompt,
            system_prompt=system_prompt,
            max_tokens=min(3200, max(1400, int(len(orig_json) * 1.8))),
            temperature=0.0,
            language=ctx.language,
            expected_key="mermaid",
            reasoning_effort="none",
        )
        return _strip_outer_fence(str((data or {}).get("mermaid") or "")) if isinstance(data, dict) else ""

    async def _repair_preserving(
        self,
        ctx: BlockContext,
        original_payload: dict[str, Any],
        recovery_hint: str,
    ) -> tuple[dict[str, Any], list[SourceAnchor], dict[str, Any]]:
        """Perform a surgical repair on an existing SVG or Mermaid figure."""
        import copy

        from deeptutor.agents.visualize.utils import validate_visualization

        from ..integrity import interactive_safety

        render_type = str(original_payload.get("render_type") or "svg")
        if render_type == "mermaid":
            orig_mermaid = str((original_payload.get("code") or {}).get("content") or "")
            new_mermaid = await self._repair_mermaid(
                ctx,
                orig_mermaid,
                str(original_payload.get("description") or ""),
                recovery_hint,
            )
            if not new_mermaid:
                raise GenerationFailure("LLM returned empty Mermaid during localized figure repair.")
            err = self._mermaid_syntax_error(new_mermaid)
            if err:
                raise GenerationFailure(f"Localized Mermaid repair failed syntax validation: {err}")
            safe, reasons = interactive_safety(new_mermaid, "mermaid")
            if not safe:
                raise GenerationFailure(f"Localized Mermaid repair failed safety validation: {'; '.join(reasons[:3])}")
            merged = copy.deepcopy(original_payload)
            merged["render_type"] = "mermaid"
            merged["code"] = {"language": "mermaid", "content": new_mermaid}
            return merged, list(ctx.block.source_anchors or []), {"recovery_mode": "localized_preserving_mermaid"}

        orig_svg = str((original_payload.get("code") or {}).get("content") or "")
        deterministic_svg = _symbolic_parabola_table(orig_svg)
        if deterministic_svg is not None:
            new_svg = deterministic_svg
        else:
            new_svg = await self._repair_static_svg(
                ctx,
                orig_svg,
                str(original_payload.get("description") or ""),
                recovery_hint,
            )
        if not new_svg:
            raise GenerationFailure("LLM returned empty SVG during localized figure repair.")
        ok, err = validate_visualization(new_svg, "svg")
        if ok:
            svg_err = _safe_static_svg_error(new_svg)
            if svg_err:
                ok, err = False, svg_err
        if ok:
            safe, reasons = interactive_safety(new_svg, "svg")
            if not safe:
                ok, err = False, "; ".join(reasons[:3])
        if not ok:
            raise GenerationFailure(f"Localized SVG repair failed validation: {err}")
        merged = copy.deepcopy(original_payload)
        merged["code"] = {"language": "svg", "content": new_svg}
        return merged, list(ctx.block.source_anchors or []), {"recovery_mode": "localized_preserving"}


__all__ = ["FigureGenerator"]
