export type ChartOutcome =
  | 'VALID_SUPPORTED'
  | 'VALID_UNSUPPORTED'
  | 'MALFORMED_OR_UNSAFE'
  | 'SEMANTICALLY_INCONSISTENT';

export type ChartSemanticMode = 'DATA_VISUALIZATION' | 'QUADRATIC_FUNCTION';
export type ChartXAxisMode = 'category' | 'numeric' | 'xy';

export interface NormalizedPoint {
  x: number;
  y: number;
  categoryLabel?: string;
}

export interface QuadraticSpec {
  a: number;
  b: number;
  c: number;
  domainMin: number;
  domainMax: number;
  vertexX: number;
  vertexY: number;
  opensUp: boolean;
  canonicalExpression: string;
  source: 'structured_math' | 'dataset_label' | 'chart_title';
}

export interface MathMismatchDetail {
  x: number;
  actualY: number;
  expectedY: number;
  residual: number;
}

export interface NormalizedSeriesStyle {
  borderColor?: string;
  backgroundColor?: string;
  backgroundColors?: string[];
  borderWidth: number;
  pointRadius: number;
  showLine: boolean;
  tension?: number;
  borderDash?: number[];
  fill: boolean;
}

export interface NormalizedSeries {
  label: string;
  points: NormalizedPoint[];
  style: NormalizedSeriesStyle;
  quadratic: QuadraticSpec | null;
}

export interface NormalizedAxis {
  type: 'category' | 'linear';
  title?: string;
  min?: number;
  max?: number;
  suggestedMin?: number;
  suggestedMax?: number;
  beginAtZero: boolean;
  showGrid: boolean;
}

export interface NormalizedChart {
  chartType: 'line' | 'bar' | 'scatter';
  semanticMode: ChartSemanticMode;
  xAxisMode: ChartXAxisMode;
  title?: string;
  subtitle?: string;
  showLegend: boolean;
  legendPosition: 'top' | 'bottom' | 'left' | 'right';
  xAxis: NormalizedAxis;
  yAxis: NormalizedAxis;
  series: NormalizedSeries[];
  renderLimitations: string[];
}

export interface ChartNormalizationResult {
  outcome: ChartOutcome;
  qualityCode: 'VISUAL' | 'CHART' | 'CHART_UNSAFE' | 'CHART_UNSUPPORTED' | 'CHART_MATH_MISMATCH';
  errorCode: string;
  message: string;
  chart: NormalizedChart | null;
  mismatches: MathMismatchDetail[];
  preservedSeries: NormalizedSeries[] | null;
}

export const CHART_LIMITS = {
  maxPayloadLength: 128_000,
  maxNestingDepth: 12,
  maxDatasets: 8,
  maxPointsPerDataset: 100,
  maxLabels: 100,
  maxTextLength: 120,
  maxNumberMagnitude: 1e9,
  maxCoefficientMagnitude: 1e6,
  zeroCoefficientEpsilon: 1e-12,
  absoluteMathTolerance: 1e-6,
  relativeMathTolerance: 1e-4
} as const;

const SUPPORTED_CHART_TYPES = new Set(['line', 'bar', 'scatter']);
const KNOWN_UNSUPPORTED_TYPES = new Set(['pie', 'doughnut', 'radar', 'bubble', 'polarArea']);
const FORBIDDEN_PROTOTYPE_KEYS = new Set(['__proto__', 'constructor', 'prototype', 'toString', 'valueOf', 'hasOwnProperty']);
const FORBIDDEN_CALLBACK_KEYS = new Set([
  'onclick', 'onhover', 'onresize', 'oncomplete', 'onprogress',
  'callback', 'callbacks', 'external', 'generatelabels', 'filter', 'sort', 'custom'
]);
const ALLOWED_ROOT_KEYS = new Set(['type', 'data', 'options', 'math']);
const ALLOWED_DATA_KEYS = new Set(['labels', 'datasets']);
const ALLOWED_DATASET_KEYS = new Set([
  'label', 'data', 'math', 'type',
  'borderColor', 'backgroundColor', 'pointBackgroundColor', 'pointBorderColor',
  'borderWidth', 'pointRadius', 'pointHoverRadius', 'pointStyle',
  'showLine', 'tension', 'fill', 'borderDash', 'order', 'hidden'
]);
const ALLOWED_OPTIONS_KEYS = new Set([
  'responsive', 'maintainAspectRatio', 'aspectRatio', 'animation',
  'interaction', 'layout', 'plugins', 'scales', 'indexAxis', 'elements'
]);
const ALLOWED_PLUGINS_KEYS = new Set(['title', 'subtitle', 'legend', 'tooltip']);
const ALLOWED_SCALES_KEYS = new Set(['x', 'y']);
const ALLOWED_AXIS_KEYS = new Set([
  'type', 'display', 'title', 'min', 'max', 'suggestedMin', 'suggestedMax',
  'beginAtZero', 'ticks', 'grid', 'border', 'position', 'stacked', 'reverse'
]);
const ALLOWED_TITLE_KEYS = new Set(['display', 'text', 'color', 'align', 'font', 'padding']);
const ALLOWED_LEGEND_KEYS = new Set(['display', 'position', 'align', 'labels']);
const ALLOWED_LEGEND_LABELS_KEYS = new Set(['color', 'boxWidth', 'usePointStyle', 'font', 'padding']);
const ALLOWED_TOOLTIP_KEYS = new Set(['enabled', 'mode', 'intersect']);
const ALLOWED_TICKS_KEYS = new Set(['stepSize', 'maxTicksLimit', 'color', 'precision', 'font', 'display']);
const ALLOWED_GRID_KEYS = new Set(['display', 'color', 'drawBorder', 'lineWidth']);
const ALLOWED_BORDER_KEYS = new Set(['display', 'color', 'width']);
const ALLOWED_FONT_KEYS = new Set(['size', 'weight', 'style', 'family']);
const ALLOWED_INTERACTION_KEYS = new Set(['mode', 'intersect']);
const ALLOWED_LAYOUT_KEYS = new Set(['padding']);
const ALLOWED_PADDING_KEYS = new Set(['top', 'right', 'bottom', 'left']);
const ALLOWED_ANIMATION_KEYS = new Set(['duration']);
const ALLOWED_ELEMENTS_KEYS = new Set(['line', 'point']);
const ALLOWED_ELEMENT_LINE_KEYS = new Set(['tension', 'borderWidth', 'fill', 'borderColor']);
const ALLOWED_ELEMENT_POINT_KEYS = new Set(['radius', 'hoverRadius', 'pointStyle', 'backgroundColor', 'borderColor']);
const ALLOWED_MATH_KEYS = new Set(['kind', 'a', 'b', 'c', 'domain', 'expression', 'variable']);
const ALLOWED_POINT_STYLES = new Set([
  'circle', 'rect', 'triangle', 'cross', 'star', 'dash', 'line', 'rectRounded', 'rectRot', 'crossRot'
]);
const ALLOWED_INTERACTION_MODES = new Set(['index', 'nearest', 'point', 'dataset', 'x', 'y']);
const ALLOWED_NAMED_COLORS = new Set([
  'black', 'white', 'red', 'green', 'blue', 'orange', 'purple', 'teal',
  'navy', 'gray', 'grey', 'slate', 'crimson', 'indigo', 'amber', 'emerald', 'transparent'
]);

const UNSAFE_STRING_RE =
  /[<>{}\x00-\x1f\x7f]|\b(?:javascript|vbscript|data|file|http|https|ftp|blob)\s*:|\/\/|\bon[a-z]{2,}\s*=|\beval\s*\(|\bFunction\s*\(|\burl\s*\(|\bexpression\s*\(|__proto__|\bconstructor\b|\bprototype\b/i;
const EVENT_KEY_RE = /^on[A-Z]/;
const HEX_COLOR_RE = /^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$/;
const RGB_COLOR_RE = /^rgba?\(\s*(?:\d{1,3}\s*,\s*){2}\d{1,3}(?:\s*,\s*(?:0|1|0?\.\d+))?\s*\)$/;
const HSL_COLOR_RE = /^hsla?\(\s*\d{1,3}(?:\.\d+)?\s*,\s*\d{1,3}(?:\.\d+)?%\s*,\s*\d{1,3}(?:\.\d+)?%(?:\s*,\s*(?:0|1|0?\.\d+))?\s*\)$/;
const FONT_FAMILY_RE = /^[A-Za-z0-9\s,\-]{1,60}$/;
const STRICT_NUMERIC_STR_RE = /^[+-]?(?:\d+(?:\.\d+)?|\.\d+)$/;

type JsonObject = Record<string, unknown>;

interface ParsedQuadraticClaim {
  a: number;
  b: number;
  c: number;
  canonicalExpression: string;
  invalidZeroA?: boolean;
}

interface QuadraticSpecInput {
  a: number;
  b: number;
  c: number;
  domainMin?: number;
  domainMax?: number;
  semanticErrorCode?: string;
  semanticError?: string;
}

interface ParsedOptions {
  title?: string;
  subtitle?: string;
  showLegend: boolean;
  legendPosition: 'top' | 'bottom' | 'left' | 'right';
  explicitXAxisType?: 'linear' | 'category';
  xTitle?: string;
  xMin?: number;
  xMax?: number;
  xSuggestedMin?: number;
  xSuggestedMax?: number;
  xBeginAtZero: boolean;
  xShowGrid: boolean;
  yTitle?: string;
  yMin?: number;
  yMax?: number;
  ySuggestedMin?: number;
  ySuggestedMax?: number;
  yBeginAtZero: boolean;
  yShowGrid: boolean;
  defaultTension?: number;
  defaultBorderWidth?: number;
  defaultPointRadius?: number;
  defaultFill?: boolean;
}

function failMalformed(errorCode: string, message: string): ChartNormalizationResult {
  return { outcome: 'MALFORMED_OR_UNSAFE', qualityCode: 'CHART', errorCode, message, chart: null, mismatches: [], preservedSeries: null };
}

function failUnsafe(errorCode: string, message: string): ChartNormalizationResult {
  return { outcome: 'MALFORMED_OR_UNSAFE', qualityCode: 'CHART_UNSAFE', errorCode, message, chart: null, mismatches: [], preservedSeries: null };
}

function failUnsupported(errorCode: string, message: string): ChartNormalizationResult {
  return { outcome: 'VALID_UNSUPPORTED', qualityCode: 'CHART_UNSUPPORTED', errorCode, message, chart: null, mismatches: [], preservedSeries: null };
}

function failInconsistent(
  errorCode: string,
  message: string,
  mismatches: MathMismatchDetail[],
  preservedSeries: NormalizedSeries[] | null
): ChartNormalizationResult {
  return { outcome: 'SEMANTICALLY_INCONSISTENT', qualityCode: 'CHART_MATH_MISMATCH', errorCode, message, chart: null, mismatches, preservedSeries };
}

function isPlainObject(v: unknown): v is JsonObject {
  return !!v && typeof v === 'object' && !Array.isArray(v);
}

function isFiniteNumber(v: unknown, maxMag: number = CHART_LIMITS.maxNumberMagnitude): v is number {
  return typeof v === 'number' && Number.isFinite(v) && Math.abs(v) <= maxMag;
}

function isSafeText(v: unknown): v is string {
  if (typeof v !== 'string') return false;
  const t = v.trim();
  return t.length >= 1 && t.length <= CHART_LIMITS.maxTextLength && !UNSAFE_STRING_RE.test(t);
}

function isSafeColorValue(v: unknown): v is string {
  if (typeof v !== 'string') return false;
  const s = v.trim();
  if (!s.length || s.length > 48) return false;
  return HEX_COLOR_RE.test(s) || RGB_COLOR_RE.test(s) || HSL_COLOR_RE.test(s) || ALLOWED_NAMED_COLORS.has(s.toLowerCase());
}

/**
 * Lightweight strict JSON pre-scanner matching System.Text.Json behavior:
 * detects nesting depth > maxNestingDepth, duplicate keys within the same object,
 * and prototype-pollution/callback keys before JS JSON.parse merges duplicates.
 */
function scanRawJsonStructure(raw: string): ChartNormalizationResult | null {
  let i = 0;
  const n = raw.length;
  const skipWs = () => { while (i < n && (raw[i] === ' ' || raw[i] === '\t' || raw[i] === '\r' || raw[i] === '\n')) i++; };

  const readString = (): string | null => {
    if (raw[i] !== '"') return null;
    const start = i;
    i++;
    while (i < n) {
      const ch = raw[i];
      if (ch === '\\') { i += 2; continue; }
      if (ch === '"') {
        i++;
        try { return JSON.parse(raw.slice(start, i)) as string; } catch { return null; }
      }
      i++;
    }
    return null;
  };

  const walk = (depth: number): ChartNormalizationResult | null => {
    skipWs();
    if (i >= n) return null;
    if (depth > CHART_LIMITS.maxNestingDepth) {
      return failMalformed('CHART_LIMIT_EXCEEDED', `Độ sâu JSON vượt quá giới hạn cho phép (${CHART_LIMITS.maxNestingDepth}).`);
    }
    const ch = raw[i];
    if (ch === '{') {
      i++;
      const seen = new Set<string>();
      skipWs();
      if (raw[i] === '}') { i++; return null; }
      while (i < n) {
        skipWs();
        const key = readString();
        if (key === null) return null;
        if (seen.has(key)) return failMalformed('CHART_DUPLICATE_KEY', `Khóa JSON bị trùng lặp: '${key}'.`);
        seen.add(key);
        if (FORBIDDEN_PROTOTYPE_KEYS.has(key)) return failUnsafe('CHART_PROTOTYPE_KEY', `Phát hiện khóa nguy hiểm '${key}'.`);
        if (FORBIDDEN_CALLBACK_KEYS.has(key.toLowerCase()) || EVENT_KEY_RE.test(key)) {
          return failUnsafe('CHART_CALLBACK_FORBIDDEN', `Không cho phép callback hoặc trình xử lý sự kiện '${key}'.`);
        }
        skipWs();
        if (raw[i] !== ':') return null;
        i++;
        const err = walk(depth + 1);
        if (err) return err;
        skipWs();
        if (raw[i] === ',') { i++; continue; }
        if (raw[i] === '}') { i++; return null; }
        return null;
      }
      return null;
    }
    if (ch === '[') {
      i++;
      skipWs();
      if (raw[i] === ']') { i++; return null; }
      while (i < n) {
        const err = walk(depth + 1);
        if (err) return err;
        skipWs();
        if (raw[i] === ',') { i++; continue; }
        if (raw[i] === ']') { i++; return null; }
        return null;
      }
      return null;
    }
    if (ch === '"') {
      const str = readString();
      if (str !== null && UNSAFE_STRING_RE.test(str)) {
        return failUnsafe('CHART_UNSAFE_VALUE', 'Phát hiện nội dung nguy hiểm, mã nhúng hoặc liên kết ngoài trong biểu đồ.');
      }
      return null;
    }
    while (i < n && !',]} \t\r\n'.includes(raw[i])) i++;
    return null;
  };

  return walk(1);
}

function preScanParsed(value: unknown, depth: number): ChartNormalizationResult | null {
  if (depth > CHART_LIMITS.maxNestingDepth) {
    return failMalformed('CHART_LIMIT_EXCEEDED', `Độ sâu JSON vượt quá giới hạn cho phép (${CHART_LIMITS.maxNestingDepth}).`);
  }
  if (typeof value === 'string') {
    if (UNSAFE_STRING_RE.test(value)) {
      return failUnsafe('CHART_UNSAFE_VALUE', 'Phát hiện nội dung nguy hiểm, mã nhúng hoặc liên kết ngoài trong biểu đồ.');
    }
    return null;
  }
  if (Array.isArray(value)) {
    for (const item of value) {
      const err = preScanParsed(item, depth + 1);
      if (err) return err;
    }
    return null;
  }
  if (isPlainObject(value)) {
    for (const key of Object.getOwnPropertyNames(value)) {
      if (FORBIDDEN_PROTOTYPE_KEYS.has(key)) {
        return failUnsafe('CHART_PROTOTYPE_KEY', `Phát hiện khóa nguy hiểm '${key}'.`);
      }
      if (FORBIDDEN_CALLBACK_KEYS.has(key.toLowerCase()) || EVENT_KEY_RE.test(key)) {
        return failUnsafe('CHART_CALLBACK_FORBIDDEN', `Không cho phép callback hoặc trình xử lý sự kiện '${key}'.`);
      }
      const err = preScanParsed(value[key], depth + 1);
      if (err) return err;
    }
  }
  return null;
}

export function evaluateQuadratic(a: number, b: number, c: number, x: number): number {
  return a * x * x + b * x + c;
}

export function isPointOnQuadratic(
  spec: Pick<QuadraticSpec, 'a' | 'b' | 'c'>,
  point: { x: number; y: number }
): { onCurve: boolean; expectedY: number; residual: number; tolerance: number } {
  const expectedY = evaluateQuadratic(spec.a, spec.b, spec.c, point.x);
  const residual = Math.abs(point.y - expectedY);
  const tolerance = Math.max(
    CHART_LIMITS.absoluteMathTolerance,
    CHART_LIMITS.relativeMathTolerance * Math.max(1.0, Math.abs(expectedY))
  );
  return { onCurve: residual <= tolerance, expectedY, residual, tolerance };
}

export function sampleQuadraticCurve(
  spec: QuadraticSpec,
  samplePoints: NormalizedPoint[],
  segments = 120
): Array<{ x: number; y: number }> {
  const count = Math.max(24, Math.min(240, Math.floor(segments)));
  const xs: number[] = [];
  const step = (spec.domainMax - spec.domainMin) / count;
  for (let i = 0; i <= count; i++) {
    xs.push(i === count ? spec.domainMax : spec.domainMin + step * i);
  }
  if (spec.vertexX >= spec.domainMin && spec.vertexX <= spec.domainMax) {
    xs.push(spec.vertexX);
  }
  for (const p of samplePoints) {
    if (p.x >= spec.domainMin && p.x <= spec.domainMax) xs.push(p.x);
  }
  xs.sort((u, v) => u - v);

  const uniqueXs: number[] = [];
  for (const x of xs) {
    if (!uniqueXs.length || Math.abs(x - uniqueXs[uniqueXs.length - 1]) > 1e-9) {
      uniqueXs.push(x);
    }
  }
  return uniqueXs.map((x) => ({ x, y: evaluateQuadratic(spec.a, spec.b, spec.c, x) }));
}

export function formatQuadratic(a: number, b: number, c: number): string {
  const parts: string[] = [];
  if (Math.abs(a) > CHART_LIMITS.zeroCoefficientEpsilon) {
    const aStr = Math.abs(a - 1) <= 1e-9 ? 'x²'
      : Math.abs(a + 1) <= 1e-9 ? '-x²'
      : `${fmtNum(a)}x²`;
    parts.push(aStr);
  }
  if (Math.abs(b) > CHART_LIMITS.zeroCoefficientEpsilon) {
    const sign = b > 0 ? (parts.length > 0 ? ' + ' : '') : (parts.length > 0 ? ' - ' : '-');
    const absB = Math.abs(b);
    parts.push(sign + (Math.abs(absB - 1) <= 1e-9 ? 'x' : `${fmtNum(absB)}x`));
  }
  if (Math.abs(c) > CHART_LIMITS.zeroCoefficientEpsilon || parts.length === 0) {
    const sign = c >= 0 ? (parts.length > 0 ? ' + ' : '') : (parts.length > 0 ? ' - ' : '-');
    parts.push(sign + fmtNum(Math.abs(c)));
  }
  return 'y = ' + parts.join('');
}

export function fmtNum(v: number): string {
  if (Math.abs(v) < 1e-12) return '0';
  return String(Number(v.toFixed(6)));
}

function tryParseNumberOrFraction(text: string): number | null {
  const slash = text.indexOf('/');
  if (slash >= 0) {
    const num = Number(text.slice(0, slash));
    const den = Number(text.slice(slash + 1));
    if (!Number.isFinite(num) || !Number.isFinite(den) || Math.abs(den) <= CHART_LIMITS.zeroCoefficientEpsilon) return null;
    const val = num / den;
    return Number.isFinite(val) ? val : null;
  }
  const val = Number(text);
  return Number.isFinite(val) ? val : null;
}

function tryParseTermCoeff(prefix: string): number | null {
  if (prefix === '' || prefix === '+') return 1;
  if (prefix === '-') return -1;
  return tryParseNumberOrFraction(prefix);
}

function trimToMathExpression(rhs: string): string {
  let out = '';
  let i = 0;
  while (i < rhs.length) {
    const ch = rhs[i];
    if ('()[],:;!?'.includes(ch)) break;
    if (/[A-Za-zÀ-ỹ]/.test(ch)) {
      const start = i;
      while (i < rhs.length && /[A-Za-zÀ-ỹ]/.test(rhs[i])) i++;
      const word = rhs.slice(start, i);
      if (word.toLowerCase() === 'x') {
        out += 'x';
        continue;
      }
      if (['sin', 'cos', 'tan', 'sqrt', 'log', 'ln', 'exp', 'abs'].includes(word.toLowerCase())) {
        out += word;
        continue;
      }
      break;
    }
    out += ch;
    i++;
  }
  return out.trim();
}

function parseQuadraticRhs(rhs: string): ParsedQuadraticClaim | null {
  const compact = rhs.replace(/\s+/g, '');
  if (!compact) return null;
  if (/(?:sin|cos|tan|sqrt|log|ln|exp|abs|\/x|x\^(?!2(?:$|[+-])))/i.test(compact)) return null;

  const terms: string[] = [];
  let start = 0;
  for (let i = 1; i < compact.length; i++) {
    if (compact[i] === '+' || compact[i] === '-') {
      terms.push(compact.slice(start, i));
      start = i;
    }
  }
  terms.push(compact.slice(start));

  let a = 0, b = 0, c = 0;
  let hasQuadTerm = false;
  for (const rawTerm of terms) {
    if (!rawTerm) return null;
    const mQuad = /^([+-]?(?:\d+(?:\.\d+)?(?:\/\d+(?:\.\d+)?)?)?)\*?x\^2$/i.exec(rawTerm);
    if (mQuad) {
      const coeff = tryParseTermCoeff(mQuad[1]);
      if (coeff === null) return null;
      a += coeff;
      hasQuadTerm = true;
      continue;
    }
    const mLin = /^([+-]?(?:\d+(?:\.\d+)?(?:\/\d+(?:\.\d+)?)?)?)\*?x$/i.exec(rawTerm);
    if (mLin) {
      const coeff = tryParseTermCoeff(mLin[1]);
      if (coeff === null) return null;
      b += coeff;
      continue;
    }
    const mConst = /^([+-]?\d+(?:\.\d+)?(?:\/\d+(?:\.\d+)?)?)$/.exec(rawTerm);
    if (mConst) {
      const val = tryParseNumberOrFraction(mConst[1]);
      if (val === null) return null;
      c += val;
      continue;
    }
    return null;
  }

  if (!hasQuadTerm) return null;
  if (
    Math.abs(a) > CHART_LIMITS.maxCoefficientMagnitude ||
    Math.abs(b) > CHART_LIMITS.maxCoefficientMagnitude ||
    Math.abs(c) > CHART_LIMITS.maxCoefficientMagnitude
  ) return null;
  if (Math.abs(a) <= CHART_LIMITS.zeroCoefficientEpsilon) {
    return { a: 0, b, c, canonicalExpression: formatQuadratic(0, b, c), invalidZeroA: true };
  }
  return { a, b, c, canonicalExpression: formatQuadratic(a, b, c) };
}

export function extractQuadraticClaims(text: string): ParsedQuadraticClaim[] {
  if (!text || text.length > CHART_LIMITS.maxTextLength) return [];
  const normalized = text
    .replace(/[−–—]/g, '-')
    .replace(/\^\{2\}/g, '^2')
    .replace(/²/g, '^2')
    .replace(/³/g, '^3')
    .replace(/\\cdot|×/g, '*')
    .replace(/\$/g, '')
    .replace(/(\d),(\d)/g, '$1.$2')
    .replace(/\\frac\s*\{\s*([+-]?\d+(?:\.\d+)?)\s*\}\s*\{\s*(\d+(?:\.\d+)?)\s*\}/g, '$1/$2')
    .replace(/\(\s*([+-]?\d+(?:\.\d+)?)\s*\/\s*(\d+(?:\.\d+)?)\s*\)/g, '$1/$2');

  const claims: ParsedQuadraticClaim[] = [];
  const re = /(?:(?<![A-Za-z0-9_])y|(?<![A-Za-z0-9_])f\s*\(\s*x\s*\))\s*=\s*([^\n;!?]+)/gi;
  let match: RegExpExecArray | null;
  while ((match = re.exec(normalized)) !== null) {
    const trimmed = trimToMathExpression(match[1].trim());
    if (!trimmed) continue;
    const parsed = parseQuadraticRhs(trimmed);
    if (parsed) claims.push(parsed);
  }
  return claims;
}

function coefficientsAgree(a1: number, b1: number, c1: number, a2: number, b2: number, c2: number): boolean {
  const close = (u: number, v: number) =>
    Math.abs(u - v) <= Math.max(CHART_LIMITS.absoluteMathTolerance, CHART_LIMITS.relativeMathTolerance * Math.max(1, Math.abs(u)));
  return close(a1, a2) && close(b1, b2) && close(c1, c2);
}

function validatePadding(val: unknown, path: string): ChartNormalizationResult | null {
  if (isFiniteNumber(val) && val >= 0 && val <= 200) return null;
  if (isPlainObject(val)) {
    for (const k of Object.keys(val)) {
      if (!ALLOWED_PADDING_KEYS.has(k)) return failUnsupported('CHART_UNSUPPORTED_OPTION', `${path}.${k} chưa được hỗ trợ.`);
      const v = val[k];
      if (!isFiniteNumber(v) || v < 0 || v > 200) return failMalformed('CHART_INVALID_OPTION', `${path}.${k} phải thuộc [0, 200].`);
    }
    return null;
  }
  return failMalformed('CHART_INVALID_OPTION', `${path} không hợp lệ.`);
}

function validateFont(val: unknown, path: string): ChartNormalizationResult | null {
  if (!isPlainObject(val)) return failMalformed('CHART_INVALID_OPTION', `${path} phải là đối tượng.`);
  for (const k of Object.keys(val)) {
    if (!ALLOWED_FONT_KEYS.has(k)) return failUnsupported('CHART_UNSUPPORTED_OPTION', `${path}.${k} chưa được hỗ trợ.`);
    const v = val[k];
    if (k === 'size' && (!isFiniteNumber(v) || v < 8 || v > 36)) return failMalformed('CHART_INVALID_OPTION', `${path}.size phải thuộc [8, 36].`);
    if (k === 'weight') {
      const ok = (typeof v === 'string' && ['normal', 'bold', 'lighter', 'bolder'].includes(v)) || (isFiniteNumber(v) && v >= 100 && v <= 900);
      if (!ok) return failMalformed('CHART_INVALID_OPTION', `${path}.weight không hợp lệ.`);
    }
    if (k === 'style' && (typeof v !== 'string' || !['normal', 'italic'].includes(v))) return failMalformed('CHART_INVALID_OPTION', `${path}.style không hợp lệ.`);
    if (k === 'family' && (typeof v !== 'string' || !FONT_FAMILY_RE.test(v))) return failMalformed('CHART_INVALID_OPTION', `${path}.family không hợp lệ.`);
  }
  return null;
}

function parseTitleObject(val: unknown, path: string): { display: boolean; text?: string; error: ChartNormalizationResult | null } {
  if (!isPlainObject(val)) return { display: false, error: failMalformed('CHART_INVALID_OPTION', `${path} phải là đối tượng.`) };
  let display = true;
  let text: string | undefined;
  for (const k of Object.keys(val)) {
    if (!ALLOWED_TITLE_KEYS.has(k)) return { display: false, error: failUnsupported('CHART_UNSUPPORTED_OPTION', `${path}.${k} chưa được hỗ trợ.`) };
    const v = val[k];
    if (k === 'display') {
      if (typeof v !== 'boolean') return { display: false, error: failMalformed('CHART_INVALID_OPTION', `${path}.display phải là boolean.`) };
      display = v;
    } else if (k === 'text') {
      if (typeof v === 'string') {
        if (!isSafeText(v)) return { display: false, error: failMalformed('CHART_INVALID_LABEL', `${path}.text không hợp lệ.`) };
        text = v.trim();
      } else if (Array.isArray(v) && v.length >= 1 && v.length <= 3 && v.every(isSafeText)) {
        const joined = v.map((s) => s.trim()).join(' ');
        if (joined.length > CHART_LIMITS.maxTextLength) return { display: false, error: failMalformed('CHART_INVALID_LABEL', `${path}.text vượt giới hạn ký tự.`) };
        text = joined;
      } else {
        return { display: false, error: failMalformed('CHART_INVALID_LABEL', `${path}.text phải là chuỗi hợp lệ.`) };
      }
    } else if (k === 'color') {
      if (!isSafeColorValue(v)) return { display: false, error: failMalformed('CHART_INVALID_STYLE', `Màu '${path}.color' không hợp lệ.`) };
    } else if (k === 'align') {
      if (typeof v !== 'string' || !['start', 'center', 'end'].includes(v)) return { display: false, error: failMalformed('CHART_INVALID_OPTION', `${path}.align không hợp lệ.`) };
    } else if (k === 'font') {
      const err = validateFont(v, `${path}.font`);
      if (err) return { display: false, error: err };
    } else if (k === 'padding') {
      const err = validatePadding(v, `${path}.padding`);
      if (err) return { display: false, error: err };
    }
  }
  return { display, text, error: null };
}

function parseOptions(root: JsonObject, limitations: string[]): { options: ParsedOptions | null; error: ChartNormalizationResult | null } {
  const opts: ParsedOptions = {
    showLegend: true,
    legendPosition: 'top',
    xBeginAtZero: false,
    xShowGrid: true,
    yBeginAtZero: true,
    yShowGrid: true
  };
  if (root.options === undefined) return { options: opts, error: null };
  if (!isPlainObject(root.options)) return { options: null, error: failMalformed('CHART_INVALID_OPTIONS', "Trường 'options' phải là đối tượng JSON.") };

  const options = root.options;
  for (const k of Object.keys(options)) {
    if (!ALLOWED_OPTIONS_KEYS.has(k)) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_OPTION', `Tùy chọn 'options.${k}' chưa được hỗ trợ.`) };
  }

  if (options.responsive !== undefined && typeof options.responsive !== 'boolean') return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.responsive phải là boolean.') };
  if (options.maintainAspectRatio !== undefined && typeof options.maintainAspectRatio !== 'boolean') return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.maintainAspectRatio phải là boolean.') };
  if (options.aspectRatio !== undefined && (!isFiniteNumber(options.aspectRatio) || options.aspectRatio < 0.5 || options.aspectRatio > 4)) {
    return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.aspectRatio phải nằm trong [0.5, 4].') };
  }

  if (options.indexAxis !== undefined) {
    if (typeof options.indexAxis !== 'string') return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.indexAxis phải là chuỗi.') };
    const v = options.indexAxis.trim();
    if (v === 'y') return { options: null, error: failUnsupported('CHART_UNSUPPORTED_INDEX_AXIS', "Trục ngang indexAxis='y' làm thay đổi hướng biểu đồ và chưa được hỗ trợ.") };
    if (v !== 'x') return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.indexAxis không hợp lệ.') };
  }

  if (options.animation !== undefined) {
    if (typeof options.animation !== 'boolean') {
      if (!isPlainObject(options.animation)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.animation không hợp lệ.') };
      for (const k of Object.keys(options.animation)) {
        if (!ALLOWED_ANIMATION_KEYS.has(k)) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_OPTION', `options.animation.${k} chưa được hỗ trợ.`) };
        const d = options.animation[k];
        if (!isFiniteNumber(d) || d < 0 || d > 10000) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.animation.duration không hợp lệ.') };
      }
    }
  }

  if (options.interaction !== undefined) {
    if (!isPlainObject(options.interaction)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.interaction phải là đối tượng.') };
    for (const k of Object.keys(options.interaction)) {
      if (!ALLOWED_INTERACTION_KEYS.has(k)) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_OPTION', `options.interaction.${k} chưa được hỗ trợ.`) };
      const v = options.interaction[k];
      if (k === 'mode' && (typeof v !== 'string' || !ALLOWED_INTERACTION_MODES.has(v))) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.interaction.mode không hợp lệ.') };
      if (k === 'intersect' && typeof v !== 'boolean') return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.interaction.intersect phải là boolean.') };
    }
  }

  if (options.layout !== undefined) {
    if (!isPlainObject(options.layout)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.layout phải là đối tượng.') };
    for (const k of Object.keys(options.layout)) {
      if (!ALLOWED_LAYOUT_KEYS.has(k)) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_OPTION', `options.layout.${k} chưa được hỗ trợ.`) };
      const err = validatePadding(options.layout[k], 'options.layout.padding');
      if (err) return { options: null, error: err };
    }
  }

  if (options.elements !== undefined) {
    if (!isPlainObject(options.elements)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.elements phải là đối tượng.') };
    for (const k of Object.keys(options.elements)) {
      if (!ALLOWED_ELEMENTS_KEYS.has(k)) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_OPTION', `options.elements.${k} chưa được hỗ trợ.`) };
      const sub = options.elements[k];
      if (!isPlainObject(sub)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', `options.elements.${k} phải là đối tượng.`) };
      if (k === 'line') {
        for (const lk of Object.keys(sub)) {
          if (!ALLOWED_ELEMENT_LINE_KEYS.has(lk)) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_OPTION', `options.elements.line.${lk} chưa được hỗ trợ.`) };
          const lv = sub[lk];
          if (lk === 'tension') {
            if (!isFiniteNumber(lv) || lv < 0 || lv > 1) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.elements.line.tension phải thuộc [0, 1].') };
            opts.defaultTension = lv;
          } else if (lk === 'borderWidth') {
            if (!isFiniteNumber(lv) || lv < 0 || lv > 12) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.elements.line.borderWidth phải thuộc [0, 12].') };
            opts.defaultBorderWidth = lv;
          } else if (lk === 'fill') {
            if (typeof lv !== 'boolean') return { options: null, error: failUnsupported('CHART_UNSUPPORTED_OPTION', 'options.elements.line.fill chỉ hỗ trợ boolean.') };
            opts.defaultFill = lv;
          } else if (lk === 'borderColor' && !isSafeColorValue(lv)) {
            return { options: null, error: failMalformed('CHART_INVALID_STYLE', 'options.elements.line.borderColor không hợp lệ.') };
          }
        }
      } else if (k === 'point') {
        for (const pk of Object.keys(sub)) {
          if (!ALLOWED_ELEMENT_POINT_KEYS.has(pk)) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_OPTION', `options.elements.point.${pk} chưa được hỗ trợ.`) };
          const pv = sub[pk];
          if (pk === 'radius') {
            if (!isFiniteNumber(pv) || pv < 0 || pv > 12) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.elements.point.radius phải thuộc [0, 12].') };
            opts.defaultPointRadius = pv;
          } else if (pk === 'hoverRadius') {
            if (!isFiniteNumber(pv) || pv < 0 || pv > 16) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.elements.point.hoverRadius phải thuộc [0, 16].') };
          } else if (pk === 'pointStyle') {
            if (typeof pv !== 'string' || !ALLOWED_POINT_STYLES.has(pv)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.elements.point.pointStyle không hợp lệ.') };
          } else if (!isSafeColorValue(pv)) {
            return { options: null, error: failMalformed('CHART_INVALID_STYLE', `options.elements.point.${pk} không hợp lệ.`) };
          }
        }
      }
    }
  }

  if (options.plugins !== undefined) {
    if (!isPlainObject(options.plugins)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.plugins phải là đối tượng.') };
    for (const pk of Object.keys(options.plugins)) {
      if (!ALLOWED_PLUGINS_KEYS.has(pk)) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_PLUGIN', `Plugin '${pk}' chưa được bộ dựng an toàn hỗ trợ.`) };
      const pv = options.plugins[pk];
      if (!isPlainObject(pv)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', `options.plugins.${pk} phải là đối tượng.`) };
      if (pk === 'title' || pk === 'subtitle') {
        const parsed = parseTitleObject(pv, `options.plugins.${pk}`);
        if (parsed.error) return { options: null, error: parsed.error };
        if (pk === 'title' && parsed.display) opts.title = parsed.text;
        if (pk === 'subtitle' && parsed.display) opts.subtitle = parsed.text;
      } else if (pk === 'legend') {
        for (const lk of Object.keys(pv)) {
          if (!ALLOWED_LEGEND_KEYS.has(lk)) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_OPTION', `options.plugins.legend.${lk} chưa được hỗ trợ.`) };
          const lv = pv[lk];
          if (lk === 'display') {
            if (typeof lv !== 'boolean') return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'legend.display phải là boolean.') };
            opts.showLegend = lv;
          } else if (lk === 'position') {
            if (typeof lv !== 'string' || !['top', 'bottom', 'left', 'right'].includes(lv)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'legend.position không hợp lệ.') };
            opts.legendPosition = lv as ParsedOptions['legendPosition'];
          } else if (lk === 'align') {
            if (typeof lv !== 'string' || !['start', 'center', 'end'].includes(lv)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'legend.align không hợp lệ.') };
          } else if (lk === 'labels') {
            if (!isPlainObject(lv)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'legend.labels phải là đối tượng.') };
            for (const llk of Object.keys(lv)) {
              if (!ALLOWED_LEGEND_LABELS_KEYS.has(llk)) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_OPTION', `legend.labels.${llk} chưa được hỗ trợ.`) };
              const llv = lv[llk];
              if (llk === 'color' && !isSafeColorValue(llv)) return { options: null, error: failMalformed('CHART_INVALID_STYLE', 'legend.labels.color không hợp lệ.') };
              if ((llk === 'boxWidth' || llk === 'padding') && (!isFiniteNumber(llv) || llv < 0 || llv > 100)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', `legend.labels.${llk} không hợp lệ.`) };
              if (llk === 'usePointStyle' && typeof llv !== 'boolean') return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'legend.labels.usePointStyle phải là boolean.') };
              if (llk === 'font') {
                const err = validateFont(llv, 'legend.labels.font');
                if (err) return { options: null, error: err };
              }
            }
          }
        }
      } else if (pk === 'tooltip') {
        for (const tk of Object.keys(pv)) {
          if (!ALLOWED_TOOLTIP_KEYS.has(tk)) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_OPTION', `options.plugins.tooltip.${tk} chưa được hỗ trợ.`) };
          const tv = pv[tk];
          if ((tk === 'enabled' || tk === 'intersect') && typeof tv !== 'boolean') return { options: null, error: failMalformed('CHART_INVALID_OPTION', `tooltip.${tk} phải là boolean.`) };
          if (tk === 'mode' && (typeof tv !== 'string' || !ALLOWED_INTERACTION_MODES.has(tv))) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'tooltip.mode không hợp lệ.') };
        }
      }
    }
  }

  if (options.scales !== undefined) {
    if (!isPlainObject(options.scales)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'options.scales phải là đối tượng.') };
    for (const sk of Object.keys(options.scales)) {
      if (!ALLOWED_SCALES_KEYS.has(sk)) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_SCALE', `Trục tọa độ 'scales.${sk}' (trục phụ/cực) chưa được hỗ trợ.`) };
      const sv = options.scales[sk];
      if (!isPlainObject(sv)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', `options.scales.${sk} phải là đối tượng.`) };
      const isX = sk === 'x';
      for (const ak of Object.keys(sv)) {
        if (!ALLOWED_AXIS_KEYS.has(ak)) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_SCALE_OPTION', `Thuộc tính trục 'scales.${sk}.${ak}' chưa được hỗ trợ.`) };
        const av = sv[ak];
        switch (ak) {
          case 'type':
            if (typeof av !== 'string') return { options: null, error: failMalformed('CHART_INVALID_OPTION', `scales.${sk}.type phải là chuỗi.`) };
            if (isX) {
              if (av !== 'linear' && av !== 'category') return { options: null, error: failUnsupported('CHART_UNSUPPORTED_SCALE_TYPE', `Kiểu trục X '${av}' chưa được hỗ trợ.`) };
              opts.explicitXAxisType = av;
            } else if (av !== 'linear') {
              return { options: null, error: failUnsupported('CHART_UNSUPPORTED_SCALE_TYPE', `Kiểu trục Y '${av}' chưa được hỗ trợ.`) };
            }
            break;
          case 'display':
            if (typeof av !== 'boolean') return { options: null, error: failMalformed('CHART_INVALID_OPTION', `scales.${sk}.display phải là boolean.`) };
            if (!av) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_HIDDEN_AXIS', `Ẩn trục '${sk}' làm sai lệch đọc tọa độ và không được hỗ trợ.`) };
            break;
          case 'stacked':
            if (typeof av !== 'boolean') return { options: null, error: failMalformed('CHART_INVALID_OPTION', `scales.${sk}.stacked phải là boolean.`) };
            if (av) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_STACKED', 'Chế độ xếp chồng (stacked: true) chưa được hỗ trợ.') };
            break;
          case 'reverse':
            if (typeof av !== 'boolean') return { options: null, error: failMalformed('CHART_INVALID_OPTION', `scales.${sk}.reverse phải là boolean.`) };
            if (av) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_REVERSED_AXIS', 'Đảo ngược trục tọa độ (reverse: true) chưa được hỗ trợ.') };
            break;
          case 'position':
            if (typeof av !== 'string') return { options: null, error: failMalformed('CHART_INVALID_OPTION', `scales.${sk}.position phải là chuỗi.`) };
            if ((isX && av !== 'bottom' && av !== 'center') || (!isX && av !== 'left' && av !== 'center')) {
              return { options: null, error: failUnsupported('CHART_UNSUPPORTED_AXIS_POSITION', `Vị trí trục '${av}' chưa được hỗ trợ.`) };
            }
            break;
          case 'title': {
            const parsed = parseTitleObject(av, `scales.${sk}.title`);
            if (parsed.error) return { options: null, error: parsed.error };
            if (parsed.display) {
              if (isX) opts.xTitle = parsed.text;
              else opts.yTitle = parsed.text;
            }
            break;
          }
          case 'min':
          case 'max':
          case 'suggestedMin':
          case 'suggestedMax':
            if (!isFiniteNumber(av)) return { options: null, error: failMalformed('CHART_INVALID_NUMBER', `scales.${sk}.${ak} phải là số hữu hạn.`) };
            if (isX) {
              if (ak === 'min') opts.xMin = av;
              else if (ak === 'max') opts.xMax = av;
              else if (ak === 'suggestedMin') opts.xSuggestedMin = av;
              else opts.xSuggestedMax = av;
            } else {
              if (ak === 'min') opts.yMin = av;
              else if (ak === 'max') opts.yMax = av;
              else if (ak === 'suggestedMin') opts.ySuggestedMin = av;
              else opts.ySuggestedMax = av;
            }
            break;
          case 'beginAtZero':
            if (typeof av !== 'boolean') return { options: null, error: failMalformed('CHART_INVALID_OPTION', `scales.${sk}.beginAtZero phải là boolean.`) };
            if (isX) opts.xBeginAtZero = av;
            else opts.yBeginAtZero = av;
            break;
          case 'ticks':
            if (!isPlainObject(av)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', `scales.${sk}.ticks phải là đối tượng.`) };
            for (const tk of Object.keys(av)) {
              if (!ALLOWED_TICKS_KEYS.has(tk)) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_OPTION', `scales.${sk}.ticks.${tk} chưa được hỗ trợ.`) };
              const tv = av[tk];
              if (tk === 'stepSize' && (!isFiniteNumber(tv) || tv <= 0)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'ticks.stepSize phải là số dương.') };
              if (tk === 'maxTicksLimit' && (!isFiniteNumber(tv) || tv < 2 || tv > 20)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'ticks.maxTicksLimit phải thuộc [2, 20].') };
              if (tk === 'precision' && (!isFiniteNumber(tv) || tv < 0 || tv > 6)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'ticks.precision phải thuộc [0, 6].') };
              if (tk === 'display' && typeof tv !== 'boolean') return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'ticks.display phải là boolean.') };
              if (tk === 'color' && !isSafeColorValue(tv)) return { options: null, error: failMalformed('CHART_INVALID_STYLE', `scales.${sk}.ticks.color không hợp lệ.`) };
              if (tk === 'font') {
                const err = validateFont(tv, `scales.${sk}.ticks.font`);
                if (err) return { options: null, error: err };
              }
            }
            break;
          case 'grid':
            if (!isPlainObject(av)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', `scales.${sk}.grid phải là đối tượng.`) };
            for (const gk of Object.keys(av)) {
              if (!ALLOWED_GRID_KEYS.has(gk)) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_OPTION', `scales.${sk}.grid.${gk} chưa được hỗ trợ.`) };
              const gv = av[gk];
              if (gk === 'display') {
                if (typeof gv !== 'boolean') return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'grid.display phải là boolean.') };
                if (isX) opts.xShowGrid = gv;
                else opts.yShowGrid = gv;
              } else if (gk === 'drawBorder' && typeof gv !== 'boolean') return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'grid.drawBorder phải là boolean.') };
              else if (gk === 'lineWidth' && (!isFiniteNumber(gv) || gv < 0 || gv > 8)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'grid.lineWidth không hợp lệ.') };
              else if (gk === 'color' && !isSafeColorValue(gv)) return { options: null, error: failMalformed('CHART_INVALID_STYLE', `scales.${sk}.grid.color không hợp lệ.`) };
            }
            break;
          case 'border':
            if (!isPlainObject(av)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', `scales.${sk}.border phải là đối tượng.`) };
            for (const bk of Object.keys(av)) {
              if (!ALLOWED_BORDER_KEYS.has(bk)) return { options: null, error: failUnsupported('CHART_UNSUPPORTED_OPTION', `scales.${sk}.border.${bk} chưa được hỗ trợ.`) };
              const bv = av[bk];
              if (bk === 'display' && typeof bv !== 'boolean') return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'border.display phải là boolean.') };
              else if (bk === 'width' && (!isFiniteNumber(bv) || bv < 0 || bv > 8)) return { options: null, error: failMalformed('CHART_INVALID_OPTION', 'border.width không hợp lệ.') };
              else if (bk === 'color' && !isSafeColorValue(bv)) return { options: null, error: failMalformed('CHART_INVALID_STYLE', `scales.${sk}.border.color không hợp lệ.`) };
            }
            break;
        }
      }
    }
  }

  if (opts.xMin !== undefined && opts.xMax !== undefined && opts.xMin >= opts.xMax) {
    return { options: null, error: failMalformed('CHART_INVALID_BOUNDS', 'scales.x.min phải nhỏ hơn scales.x.max.') };
  }
  if (opts.yMin !== undefined && opts.yMax !== undefined && opts.yMin >= opts.yMax) {
    return { options: null, error: failMalformed('CHART_INVALID_BOUNDS', 'scales.y.min phải nhỏ hơn scales.y.max.') };
  }

  if (opts.defaultTension !== undefined && opts.defaultTension > 0) {
    limitations.push('Đã bỏ qua thuộc tính làm cong thẩm mỹ (tension) để đảm bảo trung thực dữ liệu và toán học.');
  }
  if (opts.defaultFill === true) {
    limitations.push('Vùng tô diện tích (fill: true) không hiển thị trong chế độ SVG tĩnh.');
  }

  return { options: opts, error: null };
}

function parseStructuredMathSpec(val: unknown, path: string): { spec: QuadraticSpecInput | null; error: ChartNormalizationResult | null } {
  if (!isPlainObject(val)) return { spec: null, error: failMalformed('CHART_INVALID_MATH_SPEC', `'${path}' phải là đối tượng JSON.`) };
  for (const k of Object.keys(val)) {
    if (!ALLOWED_MATH_KEYS.has(k)) return { spec: null, error: failUnsupported('CHART_UNSUPPORTED_MATH_SPEC', `Thuộc tính '${path}.${k}' chưa được hỗ trợ.`) };
  }
  if (typeof val.kind !== 'string') return { spec: null, error: failMalformed('CHART_INVALID_MATH_SPEC', `'${path}.kind' là bắt buộc.`) };
  if (val.kind.trim() !== 'quadratic') {
    return { spec: null, error: failUnsupported('CHART_UNSUPPORTED_MATH_KIND', `Dạng hàm số '${val.kind}' chưa được hỗ trợ (hiện hỗ trợ 'quadratic').`) };
  }
  if (!isFiniteNumber(val.a, CHART_LIMITS.maxCoefficientMagnitude)) {
    return { spec: null, error: failMalformed('CHART_INVALID_MATH_SPEC', `'${path}.a' phải là số hữu hạn hợp lệ.`) };
  }
  const a = val.a;
  let b = 0;
  let c = 0;
  if (val.b !== undefined) {
    if (!isFiniteNumber(val.b, CHART_LIMITS.maxCoefficientMagnitude)) return { spec: null, error: failMalformed('CHART_INVALID_MATH_SPEC', `'${path}.b' phải là số hữu hạn hợp lệ.`) };
    b = val.b;
  }
  if (val.c !== undefined) {
    if (!isFiniteNumber(val.c, CHART_LIMITS.maxCoefficientMagnitude)) return { spec: null, error: failMalformed('CHART_INVALID_MATH_SPEC', `'${path}.c' phải là số hữu hạn hợp lệ.`) };
    c = val.c;
  }
  let domainMin: number | undefined;
  let domainMax: number | undefined;
  if (val.domain !== undefined) {
    if (!Array.isArray(val.domain) || val.domain.length !== 2 || !isFiniteNumber(val.domain[0]) || !isFiniteNumber(val.domain[1]) || val.domain[0] >= val.domain[1]) {
      return { spec: null, error: failMalformed('CHART_INVALID_MATH_SPEC', `'${path}.domain' phải có xMin < xMax hữu hạn.`) };
    }
    domainMin = val.domain[0];
    domainMax = val.domain[1];
  }
  if (val.variable !== undefined && (typeof val.variable !== 'string' || val.variable.trim() !== 'x')) {
    return { spec: null, error: failUnsupported('CHART_UNSUPPORTED_MATH_VARIABLE', "Hiện chỉ hỗ trợ biến độc lập 'x'.") };
  }
  let semanticErrorCode: string | undefined;
  let semanticError: string | undefined;
  if (Math.abs(a) <= CHART_LIMITS.zeroCoefficientEpsilon) {
    semanticErrorCode = 'CHART_MATH_INVALID_EQUATION';
    semanticError = 'Đặc tả hàm số bậc hai có hệ số a = 0 không hợp lệ.';
  } else if (val.expression !== undefined) {
    if (!isSafeText(val.expression)) return { spec: null, error: failMalformed('CHART_INVALID_MATH_SPEC', `'${path}.expression' không hợp lệ.`) };
    const claims = extractQuadraticClaims(val.expression);
    if (claims.length !== 1 || claims[0].invalidZeroA || !coefficientsAgree(a, b, c, claims[0].a, claims[0].b, claims[0].c)) {
      semanticErrorCode = 'CHART_MATH_MISMATCH';
      semanticError = `Biểu thức '${val.expression}' mâu thuẫn với hệ số (a, b, c) đã khai báo.`;
    }
  }
  return { spec: { a, b, c, domainMin, domainMax, semanticErrorCode, semanticError }, error: null };
}

function validateColorArray(val: unknown, maxCount: number, path: string): { colors: string[] | null; error: ChartNormalizationResult | null } {
  if (!Array.isArray(val) || val.length < 1 || val.length > Math.max(maxCount, CHART_LIMITS.maxPointsPerDataset)) {
    return { colors: null, error: failMalformed('CHART_INVALID_STYLE', `Mảng màu '${path}' có kích thước không hợp lệ.`) };
  }
  const out: string[] = [];
  for (const item of val) {
    if (!isSafeColorValue(item)) return { colors: null, error: failMalformed('CHART_INVALID_STYLE', `Định dạng màu '${path}' không nằm trong danh sách an toàn.`) };
    out.push(item.trim());
  }
  return { colors: out, error: null };
}

function parseDatasetStyle(
  ds: JsonObject,
  chartType: 'line' | 'bar' | 'scatter',
  pointCount: number,
  opts: ParsedOptions,
  limitations: string[]
): { style: NormalizedSeriesStyle | null; error: ChartNormalizationResult | null } {
  let borderColor: string | undefined;
  let backgroundColor: string | undefined;
  let backgroundColors: string[] | undefined;
  let borderWidth = opts.defaultBorderWidth ?? 2;
  let pointRadius = opts.defaultPointRadius ?? 4;
  let showLine = chartType === 'line';
  let tension = opts.defaultTension;
  let borderDash: number[] | undefined;
  let fill = opts.defaultFill ?? false;

  if (ds.borderColor !== undefined) {
    if (Array.isArray(ds.borderColor)) {
      const res = validateColorArray(ds.borderColor, pointCount, 'borderColor');
      if (res.error) return { style: null, error: res.error };
      borderColor = res.colors![0];
    } else if (isSafeColorValue(ds.borderColor)) {
      borderColor = ds.borderColor.trim();
    } else {
      return { style: null, error: failMalformed('CHART_INVALID_STYLE', "Định dạng màu 'borderColor' không nằm trong danh sách an toàn.") };
    }
  }

  if (ds.backgroundColor !== undefined) {
    if (Array.isArray(ds.backgroundColor)) {
      const res = validateColorArray(ds.backgroundColor, pointCount, 'backgroundColor');
      if (res.error) return { style: null, error: res.error };
      backgroundColors = res.colors!;
      backgroundColor = backgroundColors[0];
    } else if (isSafeColorValue(ds.backgroundColor)) {
      backgroundColor = ds.backgroundColor.trim();
    } else {
      return { style: null, error: failMalformed('CHART_INVALID_STYLE', "Định dạng màu 'backgroundColor' không nằm trong danh sách an toàn.") };
    }
  }

  for (const ck of ['pointBackgroundColor', 'pointBorderColor'] as const) {
    const cv = ds[ck];
    if (cv !== undefined) {
      if (Array.isArray(cv)) {
        const res = validateColorArray(cv, pointCount, ck);
        if (res.error) return { style: null, error: res.error };
      } else if (!isSafeColorValue(cv)) {
        return { style: null, error: failMalformed('CHART_INVALID_STYLE', `Định dạng màu '${ck}' không nằm trong danh sách an toàn.`) };
      }
    }
  }

  if (ds.borderWidth !== undefined) {
    if (!isFiniteNumber(ds.borderWidth) || ds.borderWidth < 0 || ds.borderWidth > 12) {
      return { style: null, error: failMalformed('CHART_INVALID_STYLE', 'borderWidth phải là số trong [0, 12].') };
    }
    borderWidth = ds.borderWidth;
  }

  if (ds.pointRadius !== undefined) {
    if (Array.isArray(ds.pointRadius)) {
      if (ds.pointRadius.length < 1 || ds.pointRadius.length > pointCount || !ds.pointRadius.every((v) => isFiniteNumber(v) && v >= 0 && v <= 12)) {
        return { style: null, error: failMalformed('CHART_INVALID_STYLE', 'Mảng pointRadius không hợp lệ.') };
      }
      pointRadius = ds.pointRadius[0] as number;
    } else if (isFiniteNumber(ds.pointRadius) && ds.pointRadius >= 0 && ds.pointRadius <= 12) {
      pointRadius = ds.pointRadius;
    } else {
      return { style: null, error: failMalformed('CHART_INVALID_STYLE', 'pointRadius phải nằm trong [0, 12].') };
    }
  }

  if (ds.pointHoverRadius !== undefined && (!isFiniteNumber(ds.pointHoverRadius) || ds.pointHoverRadius < 0 || ds.pointHoverRadius > 16)) {
    return { style: null, error: failMalformed('CHART_INVALID_STYLE', 'pointHoverRadius phải nằm trong [0, 16].') };
  }

  if (ds.pointStyle !== undefined && (typeof ds.pointStyle !== 'string' || !ALLOWED_POINT_STYLES.has(ds.pointStyle))) {
    return { style: null, error: failMalformed('CHART_INVALID_STYLE', 'pointStyle không hợp lệ.') };
  }

  if (ds.showLine !== undefined) {
    if (typeof ds.showLine !== 'boolean') return { style: null, error: failMalformed('CHART_INVALID_STYLE', 'showLine phải là boolean.') };
    showLine = ds.showLine;
  }

  if (ds.tension !== undefined) {
    if (!isFiniteNumber(ds.tension) || ds.tension < 0 || ds.tension > 1) {
      return { style: null, error: failMalformed('CHART_INVALID_STYLE', 'tension phải nằm trong [0, 1].') };
    }
    tension = ds.tension;
    if (ds.tension > 0) {
      limitations.push('Đã bỏ qua thuộc tính làm cong thẩm mỹ (tension) để đảm bảo trung thực dữ liệu và toán học.');
    }
  }

  if (ds.fill !== undefined) {
    if (typeof ds.fill !== 'boolean') {
      return { style: null, error: failUnsupported('CHART_UNSUPPORTED_FILL', "Thuộc tính 'fill' dạng đối tượng hoặc đích chuỗi chưa được hỗ trợ.") };
    }
    fill = ds.fill;
    if (fill) limitations.push('Vùng tô diện tích (fill: true) không hiển thị trong chế độ SVG tĩnh.');
  }

  if (ds.borderDash !== undefined) {
    if (!Array.isArray(ds.borderDash) || ds.borderDash.length > 4 || !ds.borderDash.every((v) => isFiniteNumber(v) && v >= 0 && v <= 40)) {
      return { style: null, error: failMalformed('CHART_INVALID_STYLE', 'borderDash phải là mảng tối đa 4 số không âm trong [0, 40].') };
    }
    borderDash = ds.borderDash as number[];
  }

  if (ds.order !== undefined && (!isFiniteNumber(ds.order) || !Number.isInteger(ds.order) || ds.order < -100 || ds.order > 100)) {
    return { style: null, error: failMalformed('CHART_INVALID_STYLE', 'order phải là số nguyên trong [-100, 100].') };
  }

  return {
    style: { borderColor, backgroundColor, backgroundColors, borderWidth, pointRadius, showLine, tension, borderDash, fill },
    error: null
  };
}

function tryParseAllNumericLabels(labels: unknown[]): number[] | null {
  const out: number[] = [];
  for (const item of labels) {
    if (isFiniteNumber(item)) {
      out.push(item);
    } else if (typeof item === 'string') {
      const raw = item.trim().replace(/−/g, '-').replace(/,/g, '.');
      if (STRICT_NUMERIC_STR_RE.test(raw)) {
        const parsed = Number(raw);
        if (Number.isFinite(parsed) && Math.abs(parsed) <= CHART_LIMITS.maxNumberMagnitude) {
          out.push(parsed);
          continue;
        }
      }
      return null;
    } else {
      return null;
    }
  }
  return out;
}

export function normalizeDeepTutorChart(content: string): ChartNormalizationResult {
  if (typeof content !== 'string' || !content.trim()) {
    return failMalformed('CHART_EMPTY', 'Nội dung biểu đồ trống.');
  }
  if (content.length > CHART_LIMITS.maxPayloadLength) {
    return failMalformed('CHART_LIMIT_EXCEEDED', `Cấu hình biểu đồ vượt quá giới hạn ${CHART_LIMITS.maxPayloadLength} ký tự.`);
  }

  let parsedUnknown: unknown;
  try {
    parsedUnknown = JSON.parse(content);
  } catch {
    return failMalformed('CHART_INVALID_JSON', 'Cấu hình biểu đồ phải là JSON chặt chẽ hợp lệ.');
  }

  if (!isPlainObject(parsedUnknown)) {
    return failMalformed('CHART_ROOT_NOT_OBJECT', 'Cấu hình biểu đồ phải là đối tượng JSON.');
  }

  const rawScanErr = scanRawJsonStructure(content);
  if (rawScanErr) return rawScanErr;
  const parsedScanErr = preScanParsed(parsedUnknown, 1);
  if (parsedScanErr) return parsedScanErr;

  const root = parsedUnknown;
  for (const k of Object.keys(root)) {
    if (!ALLOWED_ROOT_KEYS.has(k)) {
      return failUnsupported('CHART_UNSUPPORTED_ROOT_KEY', `Khóa gốc '${k}' chưa được hỗ trợ.`);
    }
  }

  if (typeof root.type !== 'string') {
    return failMalformed('CHART_MISSING_TYPE', "Thiếu hoặc sai kiểu trường 'type'.");
  }
  const chartTypeRaw = root.type.trim();
  if (KNOWN_UNSUPPORTED_TYPES.has(chartTypeRaw)) {
    return failUnsupported('CHART_UNSUPPORTED_TYPE', `Loại biểu đồ '${chartTypeRaw}' chưa được bộ dựng an toàn hỗ trợ.`);
  }
  if (!SUPPORTED_CHART_TYPES.has(chartTypeRaw)) {
    return failMalformed('CHART_INVALID_TYPE', `Loại biểu đồ '${chartTypeRaw}' không hợp lệ.`);
  }
  const chartType = chartTypeRaw as 'line' | 'bar' | 'scatter';

  if (!isPlainObject(root.data)) {
    return failMalformed('CHART_MISSING_DATA', "Thiếu hoặc sai đối tượng 'data'.");
  }
  const data = root.data;
  for (const k of Object.keys(data)) {
    if (!ALLOWED_DATA_KEYS.has(k)) {
      return failUnsupported('CHART_UNSUPPORTED_DATA_KEY', `Khóa dữ liệu 'data.${k}' chưa được hỗ trợ.`);
    }
  }

  const renderLimitations: string[] = [];
  const optsRes = parseOptions(root, renderLimitations);
  if (optsRes.error) return optsRes.error;
  const opts = optsRes.options!;

  let rootMath: QuadraticSpecInput | null = null;
  if (root.math !== undefined) {
    const mathRes = parseStructuredMathSpec(root.math, 'math');
    if (mathRes.error) return mathRes.error;
    rootMath = mathRes.spec;
  }

  const hasLabels = data.labels !== undefined;
  if (hasLabels && !Array.isArray(data.labels)) {
    return failMalformed('CHART_INVALID_LABELS', "Trường 'data.labels' phải là mảng.");
  }
  if (hasLabels && chartType === 'scatter') {
    return failMalformed('CHART_SCATTER_LABELS_FORBIDDEN', "Biểu đồ scatter sử dụng tọa độ {x, y} thay vì 'labels'.");
  }
  if (!hasLabels && chartType === 'bar') {
    return failMalformed('CHART_BAR_MISSING_LABELS', "Biểu đồ cột bắt buộc phải có 'data.labels'.");
  }

  const rawLabels: unknown[] = hasLabels ? (data.labels as unknown[]) : [];
  if (hasLabels) {
    if (rawLabels.length < 1 || rawLabels.length > CHART_LIMITS.maxLabels) {
      return failMalformed('CHART_LIMIT_EXCEEDED', `Số lượng nhãn phải nằm trong khoảng 1–${CHART_LIMITS.maxLabels}.`);
    }
    for (const lbl of rawLabels) {
      if (typeof lbl === 'number') {
        if (!isFiniteNumber(lbl)) return failMalformed('CHART_INVALID_NUMBER', 'Nhãn số không hữu hạn hoặc vượt giới hạn.');
      } else if (typeof lbl === 'string') {
        if (!isSafeText(lbl)) return failMalformed('CHART_INVALID_LABEL', 'Nhãn trục không hợp lệ hoặc vượt độ dài.');
      } else {
        return failMalformed('CHART_INVALID_LABEL', 'Nhãn trục phải là số hoặc chuỗi hợp lệ.');
      }
    }
  }

  if (!Array.isArray(data.datasets)) {
    return failMalformed('CHART_MISSING_DATASETS', "Thiếu mảng 'data.datasets'.");
  }
  if (data.datasets.length < 1 || data.datasets.length > CHART_LIMITS.maxDatasets) {
    return failMalformed('CHART_LIMIT_EXCEEDED', `Số lượng dãy dữ liệu phải nằm trong khoảng 1–${CHART_LIMITS.maxDatasets}.`);
  }

  const datasetInputs: Array<{
    label: string;
    hasExplicitLabel: boolean;
    rawData: unknown[];
    style: NormalizedSeriesStyle;
    math: QuadraticSpecInput | null;
  }> = [];

  for (let i = 0; i < data.datasets.length; i++) {
    const ds = data.datasets[i];
    if (!isPlainObject(ds)) return failMalformed('CHART_INVALID_DATASET', `Dãy dữ liệu #${i + 1} phải là đối tượng JSON.`);
    for (const k of Object.keys(ds)) {
      if (!ALLOWED_DATASET_KEYS.has(k)) {
        return failUnsupported('CHART_UNSUPPORTED_DATASET_KEY', `Thuộc tính 'datasets[${i}].${k}' chưa được hỗ trợ.`);
      }
    }
    if (ds.type !== undefined) {
      if (typeof ds.type !== 'string') return failMalformed('CHART_INVALID_DATASET_TYPE', `Thuộc tính 'datasets[${i}].type' phải là chuỗi.`);
      if (ds.type.trim() !== chartType) {
        return failUnsupported('CHART_UNSUPPORTED_MIXED_TYPE', 'Biểu đồ kết hợp nhiều loại dãy dữ liệu chưa được hỗ trợ.');
      }
    }
    if (ds.hidden !== undefined) {
      if (typeof ds.hidden !== 'boolean') return failMalformed('CHART_INVALID_OPTION', "Thuộc tính 'hidden' phải là boolean.");
      if (ds.hidden) return failUnsupported('CHART_UNSUPPORTED_HIDDEN_DATASET', 'Dãy dữ liệu bị ẩn làm thay đổi ngữ nghĩa hiển thị và không được hỗ trợ.');
    }

    let label = `Dãy ${i + 1}`;
    let hasExplicitLabel = false;
    if (ds.label !== undefined) {
      if (!isSafeText(ds.label)) return failMalformed('CHART_INVALID_LABEL', `Nhãn của dãy dữ liệu #${i + 1} không hợp lệ.`);
      label = ds.label.trim();
      hasExplicitLabel = true;
    }

    if (!Array.isArray(ds.data)) return failMalformed('CHART_MISSING_DATA_ARRAY', `Dãy dữ liệu #${i + 1} thiếu mảng 'data'.`);
    if (ds.data.length < 1 || ds.data.length > CHART_LIMITS.maxPointsPerDataset) {
      return failMalformed('CHART_LIMIT_EXCEEDED', `Số điểm mỗi dãy phải nằm trong khoảng 1–${CHART_LIMITS.maxPointsPerDataset}.`);
    }
    if (hasLabels && ds.data.length !== rawLabels.length) {
      return failMalformed('CHART_LABEL_DATA_LENGTH_MISMATCH', `Số điểm của dãy #${i + 1} không khớp số lượng nhãn.`);
    }

    const styleRes = parseDatasetStyle(ds, chartType, ds.data.length, opts, renderLimitations);
    if (styleRes.error) return styleRes.error;

    let dsMath: QuadraticSpecInput | null = null;
    if (ds.math !== undefined) {
      const mRes = parseStructuredMathSpec(ds.math, `datasets[${i}].math`);
      if (mRes.error) return mRes.error;
      dsMath = mRes.spec;
    }

    datasetInputs.push({ label, hasExplicitLabel, rawData: ds.data, style: styleRes.style!, math: dsMath });
  }

  const titleClaims = opts.title ? extractQuadraticClaims(opts.title) : [];
  const anyDatasetHasMathClaim =
    rootMath !== null ||
    datasetInputs.some((d) => d.math !== null || (d.hasExplicitLabel && extractQuadraticClaims(d.label).length > 0)) ||
    (datasetInputs.length === 1 && titleClaims.length === 1);

  let xAxisMode: ChartXAxisMode;
  let numericLabels: number[] | null = null;
  if (!hasLabels) {
    xAxisMode = 'xy';
  } else if (chartType === 'bar') {
    if (opts.explicitXAxisType === 'linear') {
      return failUnsupported('CHART_UNSUPPORTED_SCALE', 'Biểu đồ cột chỉ hỗ trợ trục X dạng danh mục.');
    }
    xAxisMode = 'category';
  } else {
    const allJsonNumbers = rawLabels.every((l) => typeof l === 'number');
    const parsedNums = tryParseAllNumericLabels(rawLabels);
    if (opts.explicitXAxisType === 'linear') {
      if (!parsedNums) return failMalformed('CHART_NON_NUMERIC_LINEAR_AXIS', 'Trục X tuyến tính yêu cầu mọi nhãn là số hữu hạn.');
      xAxisMode = 'numeric';
      numericLabels = parsedNums;
    } else if (opts.explicitXAxisType === 'category') {
      xAxisMode = 'category';
    } else if (allJsonNumbers && parsedNums) {
      xAxisMode = 'numeric';
      numericLabels = parsedNums;
    } else if (parsedNums && anyDatasetHasMathClaim) {
      xAxisMode = 'numeric';
      numericLabels = parsedNums;
    } else {
      xAxisMode = 'category';
    }
  }

  const rawSeriesList: Array<{ input: (typeof datasetInputs)[number]; points: NormalizedPoint[] }> = [];
  for (const input of datasetInputs) {
    const points: NormalizedPoint[] = [];
    for (let idx = 0; idx < input.rawData.length; idx++) {
      const pt = input.rawData[idx];
      if (!hasLabels) {
        if (!isPlainObject(pt)) return failMalformed('CHART_INVALID_XY_POINT', 'Dữ liệu XY yêu cầu từng phần tử là đối tượng {x, y}.');
        const keys = Object.keys(pt);
        if (keys.length !== 2 || !keys.includes('x') || !keys.includes('y') || !isFiniteNumber(pt.x) || !isFiniteNumber(pt.y)) {
          return failMalformed('CHART_INVALID_XY_POINT', "Điểm tọa độ chỉ chấp nhận khóa số hữu hạn 'x' và 'y'.");
        }
        points.push({ x: pt.x, y: pt.y });
      } else {
        if (!isFiniteNumber(pt)) return failMalformed('CHART_INVALID_NUMBER', 'Giá trị dữ liệu phải là số hữu hạn trong giới hạn.');
        const cat = String(rawLabels[idx]).trim();
        const xVal = xAxisMode === 'numeric' ? numericLabels![idx] : idx;
        points.push({ x: xVal, y: pt, categoryLabel: cat });
      }
    }
    rawSeriesList.push({ input, points });
  }

  const preservedSeries: NormalizedSeries[] = rawSeriesList.map((s) => ({
    label: s.input.label,
    points: s.points,
    style: s.input.style,
    quadratic: null
  }));

  const allPoints = rawSeriesList.flatMap((s) => s.points);
  if (xAxisMode !== 'category') {
    const minX = Math.min(...allPoints.map((p) => p.x));
    const maxX = Math.max(...allPoints.map((p) => p.x));
    if (opts.xMin !== undefined && opts.xMin > minX + CHART_LIMITS.absoluteMathTolerance) {
      return failInconsistent('CHART_AXIS_CLIPS_DATA', 'Giới hạn scales.x.min cắt bỏ điểm dữ liệu mẫu.', [], preservedSeries);
    }
    if (opts.xMax !== undefined && opts.xMax < maxX - CHART_LIMITS.absoluteMathTolerance) {
      return failInconsistent('CHART_AXIS_CLIPS_DATA', 'Giới hạn scales.x.max cắt bỏ điểm dữ liệu mẫu.', [], preservedSeries);
    }
  }
  const minY = Math.min(...allPoints.map((p) => p.y));
  const maxY = Math.max(...allPoints.map((p) => p.y));
  if (opts.yMin !== undefined && opts.yMin > minY + CHART_LIMITS.absoluteMathTolerance) {
    return failInconsistent('CHART_AXIS_CLIPS_DATA', 'Giới hạn scales.y.min cắt bỏ điểm dữ liệu mẫu.', [], preservedSeries);
  }
  if (opts.yMax !== undefined && opts.yMax < maxY - CHART_LIMITS.absoluteMathTolerance) {
    return failInconsistent('CHART_AXIS_CLIPS_DATA', 'Giới hạn scales.y.max cắt bỏ điểm dữ liệu mẫu.', [], preservedSeries);
  }

  const finalizedSeries: NormalizedSeries[] = [];
  let hasValidatedQuadratic = false;

  for (const { input, points } of rawSeriesList) {
    const labelClaims = input.hasExplicitLabel ? extractQuadraticClaims(input.label) : [];
    const structured = input.math ?? (datasetInputs.length === 1 ? rootMath : null);

    if (labelClaims.some((c) => c.invalidZeroA)) {
      return failInconsistent('CHART_MATH_INVALID_EQUATION', `Phương trình bậc hai ở dãy '${input.label}' có hệ số a = 0 không hợp lệ.`, [], preservedSeries);
    }
    if (datasetInputs.length === 1 && titleClaims.some((c) => c.invalidZeroA)) {
      return failInconsistent('CHART_MATH_INVALID_EQUATION', 'Phương trình bậc hai ở tiêu đề có hệ số a = 0 không hợp lệ.', [], preservedSeries);
    }
    if (datasetInputs.length === 1 && titleClaims.length === 1 && labelClaims.length === 1) {
      if (!coefficientsAgree(titleClaims[0].a, titleClaims[0].b, titleClaims[0].c, labelClaims[0].a, labelClaims[0].b, labelClaims[0].c)) {
        return failInconsistent(
          'CHART_MATH_MISMATCH',
          `Mâu thuẫn công thức giữa tiêu đề (${titleClaims[0].canonicalExpression}) và nhãn dữ liệu (${labelClaims[0].canonicalExpression}).`,
          [],
          preservedSeries
        );
      }
    }
    if (structured?.semanticError) {
      return failInconsistent(structured.semanticErrorCode!, structured.semanticError, [], preservedSeries);
    }
    if (structured && labelClaims.length === 1) {
      if (!coefficientsAgree(structured.a, structured.b, structured.c, labelClaims[0].a, labelClaims[0].b, labelClaims[0].c)) {
        return failInconsistent(
          'CHART_MATH_MISMATCH',
          `Mâu thuẫn giữa đặc tả toán học (${formatQuadratic(structured.a, structured.b, structured.c)}) và nhãn dữ liệu (${labelClaims[0].canonicalExpression}).`,
          [],
          preservedSeries
        );
      }
    }

    let a = 0, b = 0, c = 0;
    let explicitDomMin: number | undefined;
    let explicitDomMax: number | undefined;
    let claimSource: QuadraticSpec['source'] | null = null;

    if (structured) {
      if (Math.abs(structured.a) <= CHART_LIMITS.zeroCoefficientEpsilon) {
        return failInconsistent('CHART_MATH_INVALID_EQUATION', 'Hàm số bậc hai yêu cầu hệ số a khác 0.', [], preservedSeries);
      }
      a = structured.a;
      b = structured.b;
      c = structured.c;
      explicitDomMin = structured.domainMin;
      explicitDomMax = structured.domainMax;
      claimSource = 'structured_math';
    } else if (labelClaims.length === 1) {
      a = labelClaims[0].a;
      b = labelClaims[0].b;
      c = labelClaims[0].c;
      claimSource = 'dataset_label';
    } else if (datasetInputs.length === 1 && labelClaims.length === 0 && titleClaims.length === 1) {
      a = titleClaims[0].a;
      b = titleClaims[0].b;
      c = titleClaims[0].c;
      claimSource = 'chart_title';
    }

    if (!claimSource) {
      finalizedSeries.push({ label: input.label, points, style: input.style, quadratic: null });
      continue;
    }

    if (chartType === 'bar' || xAxisMode === 'category') {
      return failInconsistent('CHART_MATH_CATEGORY_AXIS', 'Đồ thị hàm số bậc hai không thể dựng trên trục danh mục hoặc biểu đồ cột.', [], preservedSeries);
    }

    const mismatches: MathMismatchDetail[] = [];
    for (const pt of points) {
      const check = isPointOnQuadratic({ a, b, c }, pt);
      if (!check.onCurve) {
        mismatches.push({ x: pt.x, actualY: pt.y, expectedY: check.expectedY, residual: check.residual });
      }
    }

    const canonical = formatQuadratic(a, b, c);
    if (mismatches.length > 0) {
      const first = mismatches[0];
      return failInconsistent(
        'CHART_MATH_MISMATCH',
        `Dữ liệu mẫu mâu thuẫn với công thức ${canonical}: tại x = ${fmtNum(first.x)}, giá trị mẫu y = ${fmtNum(first.actualY)} khác giá trị tính toán ${fmtNum(first.expectedY)} (${mismatches.length}/${points.length} điểm lệch).`,
        mismatches,
        preservedSeries
      );
    }

    const sampleMinX = Math.min(...points.map((p) => p.x));
    const sampleMaxX = Math.max(...points.map((p) => p.x));
    let domainMin: number;
    let domainMax: number;
    if (explicitDomMin !== undefined && explicitDomMax !== undefined) {
      if (explicitDomMin > sampleMinX + CHART_LIMITS.absoluteMathTolerance || explicitDomMax < sampleMaxX - CHART_LIMITS.absoluteMathTolerance) {
        return failInconsistent('CHART_MATH_DOMAIN_CLIPS_SAMPLES', 'Miền xác định math.domain không bao phủ toàn bộ các điểm mẫu.', [], preservedSeries);
      }
      domainMin = explicitDomMin;
      domainMax = explicitDomMax;
    } else {
      domainMin = opts.xMin !== undefined ? Math.min(opts.xMin, sampleMinX) : sampleMinX;
      domainMax = opts.xMax !== undefined ? Math.max(opts.xMax, sampleMaxX) : sampleMaxX;
    }

    if (domainMax - domainMin <= CHART_LIMITS.zeroCoefficientEpsilon) {
      return failInconsistent(
        'CHART_MATH_DEGENERATE_DOMAIN',
        `Không thể dựng đường cong ${canonical} vì các điểm mẫu có cùng hoành độ và thiếu miền vẽ 'math.domain'.`,
        [],
        preservedSeries
      );
    }

    const vertexX = -b / (2 * a);
    const vertexY = evaluateQuadratic(a, b, c, vertexX);
    finalizedSeries.push({
      label: input.label,
      points,
      style: input.style,
      quadratic: {
        a,
        b,
        c,
        domainMin,
        domainMax,
        vertexX,
        vertexY,
        opensUp: a > 0,
        canonicalExpression: canonical,
        source: claimSource
      }
    });
    hasValidatedQuadratic = true;
  }

  const semanticMode: ChartSemanticMode = hasValidatedQuadratic ? 'QUADRATIC_FUNCTION' : 'DATA_VISUALIZATION';
  const uniqueLimitations = Array.from(new Set(renderLimitations));

  return {
    outcome: 'VALID_SUPPORTED',
    qualityCode: 'VISUAL',
    errorCode: 'OK',
    message: semanticMode === 'QUADRATIC_FUNCTION'
      ? 'Đã chuẩn hóa và kiểm chứng đồ thị hàm số bậc hai.'
      : 'Đã chuẩn hóa biểu đồ dữ liệu an toàn.',
    chart: {
      chartType,
      semanticMode,
      xAxisMode,
      title: opts.title,
      subtitle: opts.subtitle,
      showLegend: opts.showLegend,
      legendPosition: opts.legendPosition,
      xAxis: {
        type: xAxisMode === 'category' ? 'category' : 'linear',
        title: opts.xTitle,
        min: opts.xMin,
        max: opts.xMax,
        suggestedMin: opts.xSuggestedMin,
        suggestedMax: opts.xSuggestedMax,
        beginAtZero: opts.xBeginAtZero,
        showGrid: opts.xShowGrid
      },
      yAxis: {
        type: 'linear',
        title: opts.yTitle,
        min: opts.yMin,
        max: opts.yMax,
        suggestedMin: opts.ySuggestedMin,
        suggestedMax: opts.ySuggestedMax,
        beginAtZero: opts.yBeginAtZero,
        showGrid: opts.yShowGrid
      },
      series: finalizedSeries,
      renderLimitations: uniqueLimitations
    },
    mismatches: [],
    preservedSeries
  };
}
