import {
  evaluateQuadratic,
  fmtNum,
  sampleQuadraticCurve,
  type NormalizedChart,
  type NormalizedSeries
} from './chartNormalizer';

const DEFAULT_PALETTE = ['#0369a1', '#b45309', '#15803d', '#7e22ce', '#be123c', '#0f766e', '#4338ca', '#713f12'];

function buildLinearTicks(min: number, max: number, includeZero: boolean, extra: number[] = []): number[] {
  const span = max - min;
  if (span <= 1e-12) return [min];
  const raw = [min, min + span * 0.25, min + span * 0.5, min + span * 0.75, max];
  if (includeZero && min < 0 && max > 0) raw.push(0);
  for (const v of extra) {
    if (v >= min && v <= max) raw.push(v);
  }
  const rounded = raw.map((v) => Number(v.toFixed(4))).sort((a, b) => a - b);
  const deduped: number[] = [];
  for (const v of rounded) {
    if (!deduped.length || Math.abs(v - deduped[deduped.length - 1]) > span * 0.08) {
      deduped.push(v);
    }
  }
  return deduped;
}

export function QuadraticGraph({ chart }: { chart: NormalizedChart }) {
  const quadSeries = chart.series.filter((s): s is NormalizedSeries & { quadratic: NonNullable<NormalizedSeries['quadratic']> } => !!s.quadratic);
  const sampledCurves = chart.series.map((s) =>
    s.quadratic ? sampleQuadraticCurve(s.quadratic, s.points, 120) : []
  );

  const allX: number[] = [];
  const allY: number[] = [];
  for (let i = 0; i < chart.series.length; i++) {
    const s = chart.series[i];
    for (const p of s.points) {
      allX.push(p.x);
      allY.push(p.y);
    }
    for (const c of sampledCurves[i]) {
      allX.push(c.x);
      allY.push(c.y);
    }
    if (s.quadratic) {
      allX.push(s.quadratic.domainMin, s.quadratic.domainMax);
      if (s.quadratic.vertexX >= s.quadratic.domainMin && s.quadratic.vertexX <= s.quadratic.domainMax) {
        allX.push(s.quadratic.vertexX);
        allY.push(s.quadratic.vertexY);
      }
    }
  }

  if (chart.xAxis.min !== undefined) allX.push(chart.xAxis.min);
  if (chart.xAxis.max !== undefined) allX.push(chart.xAxis.max);
  if (chart.xAxis.suggestedMin !== undefined) allX.push(chart.xAxis.suggestedMin);
  if (chart.xAxis.suggestedMax !== undefined) allX.push(chart.xAxis.suggestedMax);
  if (chart.xAxis.beginAtZero) allX.push(0);

  if (chart.yAxis.min !== undefined) allY.push(chart.yAxis.min);
  if (chart.yAxis.max !== undefined) allY.push(chart.yAxis.max);
  if (chart.yAxis.suggestedMin !== undefined) allY.push(chart.yAxis.suggestedMin);
  if (chart.yAxis.suggestedMax !== undefined) allY.push(chart.yAxis.suggestedMax);
  if (chart.yAxis.beginAtZero) allY.push(0);

  const left = chart.xAxis.min !== undefined ? chart.xAxis.min : Math.min(...allX);
  const right = chart.xAxis.max !== undefined ? chart.xAxis.max : Math.max(...allX);
  const low = chart.yAxis.min !== undefined ? chart.yAxis.min : Math.min(...allY);
  const high = chart.yAxis.max !== undefined ? chart.yAxis.max : Math.max(...allY);

  const hasHeader = Boolean(chart.title || chart.subtitle);
  const plotLeft = 60;
  const plotWidth = 520;
  const plotTop = hasHeader ? 54 : 34;
  const plotBottom = 242;
  const plotHeight = plotBottom - plotTop;
  const viewHeight = chart.xAxis.title ? 296 : 280;

  const mapX = (v: number) => plotLeft + plotWidth * ((v - left) / (right - left || 1));
  const mapY = (v: number) => plotBottom - plotHeight * ((v - low) / (high - low || 1));

  const xAxisY = low <= 0 && high >= 0 ? mapY(0) : plotBottom;
  const yAxisX = left <= 0 && right >= 0 ? mapX(0) : plotLeft;

  const xTicks = buildLinearTicks(left, right, true, quadSeries.map((s) => s.quadratic.vertexX));
  const yTicks = buildLinearTicks(low, high, true, quadSeries.map((s) => s.quadratic.vertexY));

  const primaryEq = quadSeries[0]?.quadratic.canonicalExpression ?? 'y = ax² + bx + c';
  const ariaLabel = chart.title
    ? `Đồ thị hàm số bậc hai: ${chart.title}`
    : quadSeries.length === 1
      ? `Đồ thị hàm số bậc hai ${primaryEq}`
      : `Đồ thị so sánh các hàm số bậc hai (${quadSeries.map((s) => s.quadratic.canonicalExpression).join(', ')})`;

  const descSummary = quadSeries
    .map((s) => {
      const q = s.quadratic;
      const dir = q.opensUp ? 'mở lên trên' : 'mở xuống dưới';
      return `${q.canonicalExpression}, đỉnh I(${fmtNum(q.vertexX)}; ${fmtNum(q.vertexY)}), ${dir}, miền x ∈ [${fmtNum(q.domainMin)}; ${fmtNum(q.domainMax)}], khớp ${s.points.length}/${s.points.length} điểm mẫu`;
    })
    .join('; ');

  return (
    <>
      {chart.showLegend && chart.series.length > 0 && (chart.title || chart.series.length > 1) && (
        <div className="lesson-chart-legend" aria-label="Chú giải đồ thị">
          {chart.series.map((s, k) => {
            const color = s.style.borderColor ?? s.style.backgroundColor ?? DEFAULT_PALETTE[k % DEFAULT_PALETTE.length];
            return (
              <span key={k} className="lesson-chart-legend-item">
                <span className="lesson-chart-swatch" style={{ backgroundColor: color }} aria-hidden="true" />
                {s.quadratic ? s.quadratic.canonicalExpression : s.label}
              </span>
            );
          })}
        </div>
      )}

      <svg
        viewBox={`0 0 600 ${viewHeight}`}
        role="img"
        aria-label={ariaLabel}
        data-chart-mode="QUADRATIC_FUNCTION"
        className="w-full"
      >
        <desc>{descSummary}</desc>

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

        {/* Subtle reference gridlines */}
        {chart.yAxis.showGrid && yTicks.map((n, idx) => (
          <line key={`gy-${idx}`} x1={plotLeft} y1={mapY(n)} x2={plotLeft + plotWidth} y2={mapY(n)} stroke="#e2e8f0" strokeWidth="1" />
        ))}
        {chart.xAxis.showGrid && xTicks.map((n, idx) => (
          <line key={`gx-${idx}`} x1={mapX(n)} y1={plotTop} x2={mapX(n)} y2={plotBottom} stroke="#e2e8f0" strokeWidth="1" />
        ))}

        {/* Coordinate axes */}
        <path
          d={`M${yAxisX} ${plotTop}V${plotBottom} M${plotLeft} ${xAxisY}H${plotLeft + plotWidth}`}
          stroke="currentColor"
          strokeWidth="1.25"
          fill="none"
        />

        {/* Axis tick labels */}
        {yTicks.map((n, idx) => (
          <text key={`yt-${idx}`} x={plotLeft - 7} y={mapY(n) + 4} textAnchor="end" fontSize="11" fill="currentColor">
            {fmtNum(n)}
          </text>
        ))}
        {xTicks.map((n, idx) => (
          <text key={`xt-${idx}`} x={mapX(n)} y={plotBottom + 18} textAnchor="middle" fontSize="11" fill="currentColor">
            {fmtNum(n)}
          </text>
        ))}

        {/* Axis titles */}
        <text x={plotLeft + plotWidth} y={plotBottom + (chart.xAxis.title ? 36 : 30)} textAnchor="end" fontSize="11" fontWeight="600" fill="currentColor">
          {chart.xAxis.title ?? 'x'}
        </text>
        <text x={plotLeft - 8} y={plotTop - 14} textAnchor="end" fontSize="11" fontWeight="600" fill="currentColor">
          {chart.yAxis.title ?? 'y'}
        </text>

        {/* Validated parabola curves + sample markers */}
        {chart.series.map((s, k) => {
          const strokeColor = s.style.borderColor ?? s.style.backgroundColor ?? DEFAULT_PALETTE[k % DEFAULT_PALETTE.length];
          const curvePts = sampledCurves[k];
          const pathD = curvePts.length
            ? curvePts
                .map((p, idx) => `${idx === 0 ? 'M' : 'L'}${mapX(p.x).toFixed(2)},${mapY(p.y).toFixed(2)}`)
                .join(' ')
            : '';

          return (
            <g key={k} fill={strokeColor}>
              {s.quadratic && pathD && (
                <path
                  data-chart-role="quadratic-curve"
                  data-equation={s.quadratic.canonicalExpression}
                  d={pathD}
                  stroke={strokeColor}
                  strokeWidth={Math.max(1.5, s.style.borderWidth)}
                  strokeDasharray={s.style.borderDash?.join(' ')}
                  fill="none"
                />
              )}

              {s.quadratic && s.quadratic.vertexX >= left && s.quadratic.vertexX <= right && (
                <circle
                  data-chart-role="vertex-marker"
                  cx={mapX(s.quadratic.vertexX)}
                  cy={mapY(s.quadratic.vertexY)}
                  r={Math.max(3, s.style.pointRadius + 1)}
                  fill="#ffffff"
                  stroke={strokeColor}
                  strokeWidth="2"
                >
                  <title>{`Đỉnh I(${fmtNum(s.quadratic.vertexX)}; ${fmtNum(s.quadratic.vertexY)}) · ${s.quadratic.canonicalExpression}`}</title>
                </circle>
              )}

              {s.points.map((p, i) => (
                <circle
                  key={i}
                  data-chart-role="sample-point"
                  cx={mapX(p.x)}
                  cy={mapY(p.y)}
                  r={Math.max(3, s.style.pointRadius)}
                  fill={strokeColor}
                >
                  <title>{`${s.quadratic ? s.quadratic.canonicalExpression : s.label} · (${fmtNum(p.x)}; ${fmtNum(p.y)})`}</title>
                </circle>
              ))}
            </g>
          );
        })}
      </svg>

      <figcaption className="lesson-chart-note">
        {quadSeries.map((s, idx) => {
          const q = s.quadratic;
          const dir = q.opensUp ? 'mở lên trên' : 'mở xuống dưới';
          return (
            <span key={idx}>
              {idx > 0 ? ' · ' : ''}
              <strong>Đồ thị hàm số bậc hai {q.canonicalExpression}</strong> · Đỉnh I({fmtNum(q.vertexX)}; {fmtNum(q.vertexY)}) · {dir} · Khớp {s.points.length}/{s.points.length} điểm mẫu.
            </span>
          );
        })}
        {chart.renderLimitations.length > 0 && (
          <span> Lưu ý: {chart.renderLimitations.join(' ')}</span>
        )}
      </figcaption>

      <details>
        <summary>Bảng dữ liệu mẫu</summary>
        <table>
          <caption>Tọa độ mẫu x → y (đã đối chiếu công thức)</caption>
          <thead>
            <tr>
              <th scope="col">Hàm số / Dãy</th>
              <th scope="col">Điểm mẫu (x → y)</th>
            </tr>
          </thead>
          <tbody>
            {chart.series.map((d, k) => {
              const color = d.style.borderColor ?? d.style.backgroundColor ?? DEFAULT_PALETTE[k % DEFAULT_PALETTE.length];
              return (
                <tr key={k}>
                  <th scope="row" style={{ color }}>
                    {d.quadratic ? `${d.label} (${d.quadratic.canonicalExpression})` : d.label}
                  </th>
                  <td>
                    {d.points
                      .map((p) => {
                        const suffix = d.quadratic
                          ? ` [f(${fmtNum(p.x)})=${fmtNum(evaluateQuadratic(d.quadratic.a, d.quadratic.b, d.quadratic.c, p.x))}]`
                          : '';
                        return `${fmtNum(p.x)} → ${fmtNum(p.y)}${suffix}`;
                      })
                      .join(' · ')}
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      </details>
    </>
  );
}
