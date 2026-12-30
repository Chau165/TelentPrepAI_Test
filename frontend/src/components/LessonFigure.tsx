import { createElement, type ReactNode } from 'react';
import {
  fmtNum,
  normalizeDeepTutorChart,
  type ChartNormalizationResult,
  type NormalizedChart,
  type NormalizedPoint
} from './chartNormalizer';
import { QuadraticGraph } from './QuadraticGraph';

const DEFAULT_COLORS = ['#0369a1', '#b45309', '#15803d', '#7e22ce', '#be123c', '#0f766e', '#4338ca', '#713f12'];

function renderDataChart(chart: NormalizedChart) {
  const isXY = chart.xAxisMode === 'xy';
  const isNumericX = chart.xAxisMode === 'xy' || chart.xAxisMode === 'numeric';
  const categories = chart.series[0]?.points.map((p) => p.categoryLabel ?? fmtNum(p.x)) ?? [];
  const all = chart.series.flatMap((d) => d.points);
  const xs = all.map((p) => p.x);
  const ys = all.map((p) => p.y);

  const rawLeft = chart.xAxis.min ?? Math.min(chart.xAxis.beginAtZero ? 0 : Math.min(0, ...xs), ...xs, ...(chart.xAxis.suggestedMin !== undefined ? [chart.xAxis.suggestedMin] : []));
  const rawRight = chart.xAxis.max ?? Math.max(chart.xAxis.beginAtZero ? 0 : Math.max(0, ...xs), ...xs, ...(chart.xAxis.suggestedMax !== undefined ? [chart.xAxis.suggestedMax] : []));
  const left = isNumericX ? rawLeft : 0;
  const right = isNumericX ? rawRight : Math.max(1, categories.length);
  const low = chart.yAxis.min ?? Math.min(chart.yAxis.beginAtZero ? 0 : Math.min(...ys), 0, ...ys, ...(chart.yAxis.suggestedMin !== undefined ? [chart.yAxis.suggestedMin] : []));
  const high = chart.yAxis.max ?? Math.max(chart.yAxis.beginAtZero ? 0 : Math.max(...ys), 0, ...ys, ...(chart.yAxis.suggestedMax !== undefined ? [chart.yAxis.suggestedMax] : []));

  const hasHeader = Boolean(chart.title || chart.subtitle);
  const plotLeft = 60;
  const plotWidth = 520;
  const plotTop = hasHeader ? 54 : 34;
  const plotBottom = 238;
  const plotHeight = plotBottom - plotTop;
  const viewHeight = chart.xAxis.title ? 296 : 280;

  // Preserve exact 60..580 horizontal mapping for numeric/XY coordinates and centered category buckets.
  const mapX = (v: number) =>
    plotLeft + plotWidth * (isNumericX ? (v - left) / (right - left || 1) : (v + 0.5) / (categories.length || 1));
  const mapY = (v: number) => plotBottom - plotHeight * ((v - low) / (high - low || 1));
  const barWidth = 400 / (categories.length || 1) / chart.series.length;

  const xTicks: Array<number | string> = isNumericX
    ? Array.from(new Set([left, 0, right].filter((v) => v >= left && v <= right))).sort((a, b) => a - b)
    : categories;
  const yTicks = Array.from(new Set([low, 0, high].filter((v) => v >= low && v <= high))).sort((a, b) => a - b);

  const formatValue = (p: NormalizedPoint) =>
    `${isNumericX ? fmtNum(p.x) : (p.categoryLabel ?? categories[p.x] ?? fmtNum(p.x))} → ${fmtNum(p.y)}`;

  const ariaLabel = chart.title ? `Biểu đồ dữ liệu: ${chart.title}` : 'Biểu đồ dữ liệu';
  const yAxisX = isNumericX && left <= 0 && right >= 0 ? mapX(0) : plotLeft;
  const xAxisY = low <= 0 && high >= 0 ? mapY(0) : plotBottom;

  return (
    <>
      {chart.showLegend && chart.series.length > 0 && (chart.title || chart.series.length > 1) && (
        <div className="lesson-chart-legend" aria-label="Chú giải biểu đồ">
          {chart.series.map((s, k) => {
            const color = s.style.borderColor ?? s.style.backgroundColor ?? DEFAULT_COLORS[k % DEFAULT_COLORS.length];
            return (
              <span key={k} className="lesson-chart-legend-item">
                <span className="lesson-chart-swatch" style={{ backgroundColor: color }} aria-hidden="true" />
                {s.label}
              </span>
            );
          })}
        </div>
      )}

      <svg
        viewBox={`0 0 600 ${viewHeight}`}
        role="img"
        aria-label={ariaLabel}
        data-chart-mode="DATA_VISUALIZATION"
        data-x-axis-mode={chart.xAxisMode}
        className="w-full"
      >
        <desc>{`Biểu đồ ${chart.chartType} hiển thị ${chart.series.length} dãy dữ liệu (${all.length} điểm).`}</desc>

        {chart.title && (
          <text x="320" y="18" textAnchor="middle" fontSize="14" fontWeight="700" fill="currentColor">
            {chart.title}
          </text>
        )}
        {chart.subtitle && (
          <text x="320" y="34" textAnchor="middle" fontSize="11" fill="#475569">
            {chart.subtitle}
          </text>
        )}

        {chart.yAxis.showGrid && yTicks.map((n, idx) => (
          <line key={`gy-${idx}`} x1={plotLeft} y1={mapY(n)} x2={plotLeft + plotWidth} y2={mapY(n)} stroke="#e2e8f0" strokeWidth="1" />
        ))}

        <path d={`M${yAxisX} ${plotTop}V${plotBottom} M${plotLeft} ${xAxisY}H${plotLeft + plotWidth}`} stroke="currentColor" fill="none" />

        {yTicks.map((n) => (
          <text key={n} x="55" y={mapY(n)} textAnchor="end" fontSize="12" fill="currentColor">
            {fmtNum(n)}
          </text>
        ))}

        {xTicks.map((s, i) =>
          i % Math.ceil(xTicks.length / 10) === 0 ? (
            <text key={i} x={mapX(isNumericX ? Number(s) : i)} y="262" textAnchor="middle" fontSize="12" fill="currentColor">
              {typeof s === 'number' ? fmtNum(s) : s}
            </text>
          ) : null
        )}

        {chart.xAxis.title && (
          <text x={plotLeft + plotWidth / 2} y="286" textAnchor="middle" fontSize="11" fontWeight="600" fill="currentColor">
            {chart.xAxis.title}
          </text>
        )}
        {chart.yAxis.title && (
          <text x={plotLeft - 8} y={plotTop - 16} textAnchor="end" fontSize="11" fontWeight="600" fill="currentColor">
            {chart.yAxis.title}
          </text>
        )}

        {chart.series.map(({ points, label, style }, k) => {
          const fallbackColor = DEFAULT_COLORS[k % DEFAULT_COLORS.length];
          const strokeColor = style.borderColor ?? style.backgroundColor ?? fallbackColor;
          const fillColor = style.backgroundColor ?? style.borderColor ?? fallbackColor;
          return (
            <g key={k} fill={fillColor}>
              {chart.chartType !== 'bar' && style.showLine && (
                <polyline
                  points={points.map((p) => `${mapX(p.x)},${mapY(p.y)}`).join(' ')}
                  stroke={strokeColor}
                  strokeWidth={Math.max(1, style.borderWidth)}
                  strokeDasharray={style.borderDash?.join(' ')}
                  fill="none"
                />
              )}
              {points.map((p, i) =>
                chart.chartType !== 'bar' ? (
                  <circle key={i} cx={mapX(p.x)} cy={mapY(p.y)} r={Math.max(2, style.pointRadius)} fill={strokeColor}>
                    <title>{`${label} · ${formatValue(p)}`}</title>
                  </circle>
                ) : (
                  <rect
                    key={i}
                    x={mapX(i) + (k - chart.series.length / 2) * barWidth}
                    width={barWidth}
                    y={Math.min(mapY(p.y), mapY(0))}
                    height={Math.abs(mapY(p.y) - mapY(0))}
                    fill={style.backgroundColors?.[i] ?? fillColor}
                  >
                    <title>{`${label} · ${formatValue(p)}`}</title>
                  </rect>
                )
              )}
            </g>
          );
        })}
      </svg>

      {((isXY && chart.chartType === 'line') || chart.renderLimitations.length > 0) && (
        <figcaption className="lesson-chart-note">
          {isXY && chart.chartType === 'line' && (
            <span>Biểu đồ dữ liệu mẫu: các đoạn thẳng nối điểm mẫu theo thứ tự dữ liệu (không phải đường cong hàm số liên tục). </span>
          )}
          {chart.renderLimitations.length > 0 && <span>{chart.renderLimitations.join(' ')}</span>}
        </figcaption>
      )}

      <details>
        <summary>Bảng dữ liệu</summary>
        <table>
          <caption>{isNumericX ? 'Tọa độ x → y' : 'Nhãn → giá trị'}</caption>
          <tbody>
            {chart.series.map((d, k) => {
              const color = d.style.borderColor ?? d.style.backgroundColor ?? DEFAULT_COLORS[k % DEFAULT_COLORS.length];
              return (
                <tr key={k}>
                  <th scope="row" style={{ color }}>{d.label}</th>
                  {d.points.map((p, i) => <td key={i}>{formatValue(p)}</td>)}
                </tr>
              );
            })}
          </tbody>
        </table>
      </details>
    </>
  );
}

function renderMathMismatchWarning(result: ChartNormalizationResult) {
  return (
    <div className="lesson-chart-alert" role="alert">
      <p>
        <strong>Cảnh báo mâu thuẫn toán học ({result.errorCode}):</strong> {result.message}
      </p>
      <p>
        Không hiển thị đường cong hàm số để tránh sai lệch kiến thức. Cần Quản lý học thuật kiểm tra và sửa dữ liệu biểu đồ trước khi phê duyệt.
      </p>
      {result.mismatches.length > 0 && (
        <ul>
          {result.mismatches.slice(0, 6).map((m, i) => (
            <li key={i}>
              Tại x = {fmtNum(m.x)}: giá trị mẫu y = {fmtNum(m.actualY)}, giá trị theo công thức = {fmtNum(m.expectedY)}
            </li>
          ))}
        </ul>
      )}
      {result.preservedSeries && result.preservedSeries.length > 0 && (
        <details open>
          <summary>Bảng dữ liệu mẫu gốc (cần rà soát)</summary>
          <table>
            <caption>Dữ liệu gốc được bảo toàn theo đúng thứ tự đầu vào</caption>
            <tbody>
              {result.preservedSeries.map((d, k) => (
                <tr key={k}>
                  <th scope="row">{d.label}</th>
                  {d.points.map((p, i) => (
                    <td key={i}>{`${p.categoryLabel ?? fmtNum(p.x)} → ${fmtNum(p.y)}`}</td>
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
        </details>
      )}
    </div>
  );
}

function renderChart(content: string): ReactNode {
  const result = normalizeDeepTutorChart(content);
  if (result.outcome === 'VALID_SUPPORTED' && result.chart) {
    return result.chart.semanticMode === 'QUADRATIC_FUNCTION'
      ? <QuadraticGraph chart={result.chart} />
      : renderDataChart(result.chart);
  }
  if (result.outcome === 'SEMANTICALLY_INCONSISTENT') {
    return renderMathMismatchWarning(result);
  }
  if (result.outcome === 'VALID_UNSUPPORTED') {
    return (
      <p role="status" className="lesson-chart-note">
        Biểu đồ hợp lệ nhưng chưa được bộ dựng an toàn hỗ trợ ({result.errorCode}): {result.message}
      </p>
    );
  }
  return (
    <p role="status">
      Không thể hiển thị hình an toàn. Cần kiểm tra định dạng và dữ liệu.
    </p>
  );
}

// Validate the producer's bounded quadratic form before allowing its metadata.
// This checks geometry only; it does not verify labels or academic coverage.
function validQuadraticMetadata(root: Element): boolean {
  const raw = root.getAttribute('data-quadratic');
  if (!raw) return false;
  const values = raw.split(',').map((x) => x.trim());
  if (values.length !== 5 || values.some((x) => !/^-?\d+(?:\.\d+)?$/.test(x))) return false;
  const [a, ox, oy, sx, sy] = values.map(Number);
  if (![a, ox, oy, sx, sy].every((n) => Number.isFinite(n) && Math.abs(n) <= 1000000) || a === 0 || sx <= 0 || sy <= 0) return false;
  const curves = root.querySelectorAll('path[data-role="quadratic-curve"]');
  if (curves.length !== 1) return false;
  const number = '(-?\\d+(?:\\.\\d+)?)';
  const path = new RegExp(`^M\\s*${number}\\s+${number}\\s+Q\\s*${number}\\s+${number}\\s+${number}\\s+${number}\\s*$`)
    .exec(curves[0].getAttribute('d') ?? '');
  if (!path) return false;
  const [x0, y0, cx, cy, x1, y1] = path.slice(1).map(Number);
  const expectedY = (x: number) => oy - a * ((x - ox) / sx) ** 2 * sy;
  const near = (x: number, y: number) => Number.isFinite(x) && Number.isFinite(y) && Math.abs(x - y) <= 0.05;
  const mid = (x0 + x1) / 2;
  if (x0 >= x1 || !near(cx, mid) || !near(y0, expectedY(x0)) || !near(y1, expectedY(x1)) ||
      !near((y0 + 2 * cy + y1) / 4, expectedY(mid))) return false;
  const axes = root.querySelectorAll('path[data-role="axes"]');
  if (axes.length !== 1) return false;
  const axisPath = new RegExp(`^M\\s*${number}\\s+${number}\\s*H\\s*${number}\\s+M\\s*${number}\\s+${number}\\s*V\\s*${number}\\s*$`)
    .exec(axes[0].getAttribute('d') ?? '');
  if (!axisPath) return false;
  const [left, axisY, right, axisX, top, bottom] = axisPath.slice(1).map(Number);
  if (!near(axisX, ox) || !near(axisY, oy) || left >= ox || right <= ox || top >= oy || bottom <= oy) return false;
  const points = Array.from(root.querySelectorAll('circle'));
  if (points.length < 3) return false;
  return points.every((point) => {
    const x = point.getAttribute('cx'), y = point.getAttribute('cy');
    return x !== null && y !== null && /^-?\d+(?:\.\d+)?$/.test(x) && /^-?\d+(?:\.\d+)?$/.test(y) &&
      near(Number(y), expectedY(Number(x)));
  });
}

// Rebuild a small static SVG subset. Never inject the provider's markup or load URLs.
function drawing(source: string) {
  if (/<!|<\?|&/.test(source)) return null;
  const root = new DOMParser().parseFromString(source, 'image/svg+xml').documentElement;
  if (root.tagName !== 'svg' || root.querySelectorAll('*').length > 500) return null;
  const quadratic = root.hasAttribute('data-quadratic') && validQuadraticMetadata(root);
  function draw(el: Element, key: number, depth: number): ReactNode {
    if (depth > 14 || !/^(svg|g|line|rect|circle|ellipse|polyline|polygon|path|text|title)$/.test(el.tagName)) throw Error();
    const props: Record<string, string | number> = { key };
    for (const a of Array.from(el.attributes)) {
      if (a.name === 'xmlns') continue;
      if (quadratic && depth === 0 && a.name === 'data-quadratic') continue;
      if (quadratic && el.tagName === 'path' && a.name === 'data-role' && /^(axes|quadratic-curve)$/.test(a.value)) continue;
      if (
        !/^(viewBox|width|height|x|y|x1|x2|y1|y2|cx|cy|r|rx|ry|points|d|fill|stroke|stroke-width|font-size|text-anchor|opacity)$/.test(a.name) ||
        !/^[\w#.,+\s%-]+$/.test(a.value)
      ) throw Error();
      props[a.name.replace(/-([a-z])/g, (_, c) => c.toUpperCase())] = a.value;
    }
    if (depth === 0) props.role = 'img';
    return createElement(
      el.tagName,
      props,
      el.tagName === 'text' || el.tagName === 'title'
        ? el.textContent
        : Array.from(el.children).map((child, i) => draw(child, i, depth + 1))
    );
  }
  return draw(root, 0, 0);
}

// Parse a small, static flowchart subset as text. Never evaluate Mermaid, HTML or styles.
function diagram(content: string) {
  if (/%%\{|javascript:|\bclick\s|<\s*\/?\s*(?!br\b)[a-z]|&/i.test(content)) return null;
  const statements: string[] = [];
  let current = '', depth = 0, quoted = false;
  for (const char of content.trim()) {
    if (char === '"') quoted = !quoted;
    if (!quoted && (char === '[' || char === '{')) depth++;
    if (!quoted && (char === ']' || char === '}')) depth--;
    if (depth < 0 || depth > 1) return null;
    if (!quoted && depth === 0 && (char === ';' || char === '\n')) {
      if (current.trim()) statements.push(current.trim());
      current = '';
    } else current += char;
    if (current.length > 2000 || statements.length > 60) return null;
  }
  if (depth !== 0 || quoted) return null;
  if (current.trim()) statements.push(current.trim());
  const [header, ...lines] = statements;
  if (!/^(graph|flowchart) (TD|TB|LR)$/.test(header ?? '')) return null;
  const edges = lines.filter((line) => {
    // These declarations only control appearance. Accept a fixed color-only
    // subset and render no CSS, links, click handlers or embedded HTML.
    if (/^classDef\s+\w+\s+(?:fill|stroke|color):#[0-9a-f]{3,8}(?:,\s*(?:fill|stroke|color):#[0-9a-f]{3,8})*$/i.test(line)) return false;
    if (/^class\s+\w+(?:,\w+)*\s+\w+$/.test(line)) return false;
    return true;
  });
  if (!edges.length || edges.length > 40) return null;
  const names = new Map<string, string>();
  const node = '(\\w+)(?:\\[("[^"\\[\\]]*"|[^\\[\\]"]*)\\]|\\{([^{}]*)\\})?';
  const nodeOnly = new RegExp(`^${node}$`, 'u');
  const stepEdge = new RegExp(`^(?:-->\\s*\\|([^|\\n]{1,80}?)\\|\\s*|-->\\s*|--\\s+(.{1,80}?)\\s+-->\\s*|-\\.\\s*(.{1,80}?)\\s*\\.->\\s*)${node}`, 'u');
  const startNode = new RegExp(`^${node}\\s*`, 'u');
  const clean = (value: string) => {
    const text = value.replace(/^"|"$/g, '').replace(/<br\s*\/?>/gi, ' · ').trim();
    if (text.length > 500 || !/^[\p{L}\p{M}\p{N}\s.,:;?!()=+\-−×÷/<>√±≠·]*$/u.test(text)) throw Error();
    return text;
  };
  const registerNode = (id: string, squareLabel?: string, braceLabel?: string) => {
    if (squareLabel || braceLabel) names.set(id, clean(squareLabel || braceLabel || ''));
  };
  const pairs: Array<[string, string, string]> = [];
  for (const line of edges) {
    const standalone = nodeOnly.exec(line);
    if (standalone) {
      registerNode(standalone[1], standalone[2], standalone[3]);
      continue;
    }
    const first = startNode.exec(line);
    if (!first) throw Error();
    registerNode(first[1], first[2], first[3]);
    let from = first[1];
    let rest = line.slice(first[0].length);
    if (!rest) throw Error();
    while (rest.length > 0) {
      const m = stepEdge.exec(rest);
      if (!m) throw Error();
      registerNode(m[4], m[5], m[6]);
      pairs.push([from, m[4], clean(m[1] || m[2] || m[3] || '')]);
      if (pairs.length > 40) throw Error();
      from = m[4];
      rest = rest.slice(m[0].length).trimStart();
    }
  }
  if (!pairs.length) return null;
  return <ol aria-label="Sơ đồ">{pairs.map(([a, b, label], i) => <li key={i}>{names.get(a) || a} → {names.get(b) || b}{label ? ` (${label})` : ''}</li>)}</ol>;
}

export function LessonFigure({ format, content }: { format: string; content: string }) {
  try {
    if (content.length <= 128000) {
      if (format === 'chartjs') return <figure>{renderChart(content)}</figure>;
      const figure = format === 'svg' ? drawing(content) : format === 'mermaid' ? diagram(content) : null;
      if (figure) return <figure>{figure}</figure>;
    }
  } catch { /* malformed or outside the allowlist */ }
  return <p role="status">Không thể hiển thị hình an toàn. Cần kiểm tra định dạng và dữ liệu.</p>;
}
