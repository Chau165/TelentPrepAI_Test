import { ApiError } from './academicApi';
import type { GenerationJob, LessonContentData, StagedSource } from './types';

export type BadgeTone = 'neutral' | 'info' | 'success' | 'warning' | 'danger' | 'brand';

export function toUserMessage(error: unknown): string {
  if (error instanceof ApiError) {
    if (error.status === 401) return 'Phiên đăng nhập đã hết hạn hoặc không hợp lệ. Vui lòng đăng nhập lại.';
    if (error.status === 403) return error.message || 'Tài khoản không có quyền thực hiện thao tác này.';
    if (error.status === 0) return error.message;
    if (error.status >= 500 && !error.message) return 'Máy chủ gặp sự cố. Vui lòng thử lại sau ít phút.';
    return error.message;
  }
  if (error instanceof Error) return error.message;
  return 'Đã xảy ra lỗi không mong muốn. Vui lòng thử lại.';
}

export function formatDateTime(value: string | null | undefined): string {
  if (!value) return '—';
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return value;
  return new Intl.DateTimeFormat('vi-VN', {
    day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit'
  }).format(date);
}

export function formatDate(value: string | null | undefined): string {
  if (!value) return '—';
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return value;
  return new Intl.DateTimeFormat('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric' }).format(date);
}

export function formatBytes(bytes: number): string {
  if (!Number.isFinite(bytes) || bytes < 1024) return `${bytes} B`;
  const units = ['KB', 'MB', 'GB'];
  let value = bytes / 1024;
  let index = 0;
  while (value >= 1024 && index < units.length - 1) {
    value /= 1024;
    index += 1;
  }
  return `${value.toFixed(value >= 10 ? 0 : 1)} ${units[index]}`;
}

export function formatElapsed(fromIso: string, nowMs = Date.now()): string {
  const start = new Date(fromIso).getTime();
  if (Number.isNaN(start) || nowMs < start) return '0 phút';
  const totalMinutes = Math.floor((nowMs - start) / 60000);
  if (totalMinutes < 1) return 'dưới 1 phút';
  if (totalMinutes < 60) return `${totalMinutes} phút`;
  const hours = Math.floor(totalMinutes / 60);
  const minutes = totalMinutes % 60;
  return minutes ? `${hours} giờ ${minutes} phút` : `${hours} giờ`;
}

export function curriculumStatusLabel(status: string): string {
  return ({ DRAFT: 'Bản nháp', PUBLISHED: 'Đã xuất bản', ARCHIVED: 'Đã lưu trữ' } as Record<string, string>)[status] ?? status;
}

export function curriculumStatusTone(status: string): BadgeTone {
  if (status === 'PUBLISHED') return 'success';
  if (status === 'ARCHIVED') return 'neutral';
  return 'warning';
}

export function rulesetStatusLabel(status: string): string {
  return ({ DRAFT: 'Bản nháp', PUBLISHED: 'Đã xuất bản', RETIRED: 'Ngừng áp dụng' } as Record<string, string>)[status] ?? status;
}

export function rulesetStatusTone(status: string): BadgeTone {
  if (status === 'PUBLISHED') return 'success';
  if (status === 'RETIRED') return 'neutral';
  return 'warning';
}

export function scopeTypeLabel(scope: string): string {
  return ({ NATIONAL: 'Toàn quốc', PROVINCE: 'Cấp tỉnh/thành phố', SCHOOL: 'Cấp trường' } as Record<string, string>)[scope] ?? scope;
}

export function schoolTypeLabel(type: string | null): string {
  if (!type) return 'Chưa xác định';
  return ({
    GENERAL: 'Trung học phổ thông',
    SPECIALIZED: 'Trường chuyên/năng khiếu',
    OTHER: 'Loại khác',
    UNKNOWN: 'Chưa xác định'
  } as Record<string, string>)[type] ?? type;
}

export function unitTypeLabel(type: string): string {
  return ({ CHAPTER: 'Chương', TOPIC: 'Chủ đề', LESSON: 'Bài học' } as Record<string, string>)[type] ?? type;
}

export function questionStatusLabel(status: string): string {
  return ({
    DRAFT: 'Bản nháp', IN_REVIEW: 'Chờ duyệt', APPROVED: 'Đã duyệt', REJECTED: 'Bị từ chối'
  } as Record<string, string>)[status] ?? status;
}

export function questionStatusTone(status: string): BadgeTone {
  switch (status) {
    case 'APPROVED': return 'success';
    case 'IN_REVIEW': return 'warning';
    case 'REJECTED': return 'danger';
    default: return 'neutral';
  }
}

export function questionTypeLabel(type: string): string {
  return ({
    MCQ: 'Trắc nghiệm',
    SHORT_ANSWER: 'Trả lời ngắn',
    PROOF_ESSAY: 'Tự luận / chứng minh',
    SCAFFOLDED: 'Câu hỏi nhiều bước'
  } as Record<string, string>)[type] ?? type;
}

export function originTypeLabel(origin: string): string {
  return ({ HUMAN: 'Người soạn', IMPORT: 'Nhập từ ngoài', AI: 'AI sinh' } as Record<string, string>)[origin] ?? origin;
}

export function materialTypeLabel(type: string | null | undefined): string {
  if (!type) return 'Khác';
  return ({
    PDF: 'Tài liệu PDF', DOCX: 'Tài liệu Word', SLIDES: 'Bài trình chiếu', IMAGE: 'Hình ảnh',
    WEB_LINK: 'Liên kết web', OTHER: 'Tệp khác'
  } as Record<string, string>)[type] ?? type;
}

export function sourceStatusLabel(status: string): string {
  return ({
    STAGED: 'Đã tải lên',
    LINKED: 'Đã liên kết',
    INDEXING: 'Đang lập chỉ mục',
    INDEXED: 'Đã lập chỉ mục',
    INDEX_FAILED: 'Lập chỉ mục thất bại',
    BLOCKED: 'Bị chặn',
    FAILED: 'Thất bại'
  } as Record<string, string>)[status] ?? status;
}

export function sourceStatusTone(status: string): BadgeTone {
  switch (status) {
    case 'INDEXED': return 'success';
    case 'INDEXING': return 'info';
    case 'LINKED': return 'brand';
    case 'STAGED': return 'neutral';
    case 'BLOCKED': return 'warning';
    case 'INDEX_FAILED':
    case 'FAILED': return 'danger';
    default: return 'neutral';
  }
}

export function jobStageLabel(stage: string): string {
  return ({
    QUEUED: 'Đang xếp hàng',
    BOOK_CREATION_REQUESTED: 'Đang chuẩn bị sách từ tài liệu nguồn',
    BOOK_CREATED: 'Đã tạo sách, đang xác nhận đề xuất nội dung',
    PROPOSAL_CONFIRMED: 'Đã xác nhận đề xuất, đang tạo cấu trúc',
    SPINE_CONFIRMED: 'Đã xác nhận cấu trúc, đang lấy nội dung bài học',
    CONTENT_RETRIEVED: 'Đã lấy nội dung, đang lưu bản nháp',
    PERSISTED: 'Đã lưu bản nháp vào chương trình',
    COMPLETED: 'Hoàn tất',
    FAILED: 'Thất bại',
    BLOCKED: 'Bị chặn',
    PARTIAL: 'Hoàn tất một phần'
  } as Record<string, string>)[stage] ?? stage;
}

export function jobStatusLabel(job: Pick<GenerationJob, 'status' | 'stage' | 'isBlueprintManaged' | 'academicValidationStatus'>): string {
  switch (job.status) {
    case 'QUEUED': return 'Đang xếp hàng';
    case 'RUNNING': return jobStageLabel(job.stage || 'QUEUED');
    case 'COMPLETED':
      if (job.isBlueprintManaged) {
        if (job.academicValidationStatus === 'TECHNICAL_PENDING') return 'Đã sinh học liệu · kiểm định chờ xử lý kỹ thuật';
        if (job.academicValidationStatus === 'ATTEMPTED') return 'Đã sinh học liệu · đã chạy kiểm định, xem kết quả rà soát';
        return 'Đã sinh học liệu · trạng thái kiểm định chưa hoàn tất hoặc chưa rõ';
      }
      return 'Hoàn tất – bản nháp đã sẵn sàng';
    case 'PARTIAL': return 'Hoàn tất một phần';
    case 'BLOCKED': return 'Bị chặn';
    case 'FAILED': return 'Thất bại';
    default: return job.status;
  }
}

export function jobStatusTone(job: Pick<GenerationJob, 'status' | 'isBlueprintManaged' | 'academicValidationStatus'>): BadgeTone {
  switch (job.status) {
    case 'COMPLETED': return job.isBlueprintManaged
      ? job.academicValidationStatus === 'ATTEMPTED' ? 'info' : 'warning'
      : 'success';
    case 'RUNNING':
    case 'QUEUED': return 'info';
    case 'PARTIAL':
    case 'BLOCKED': return 'warning';
    case 'FAILED': return 'danger';
    default: return 'neutral';
  }
}

export function isTerminalJob(job: Pick<GenerationJob, 'status'>): boolean {
  return ['COMPLETED', 'FAILED', 'BLOCKED', 'PARTIAL'].includes(job.status);
}

export function parseLessonContent(contentJson: string | null): {
  data: LessonContentData | null;
  error: string | null;
  body: string;
} {
  if (!contentJson) return { data: null, error: null, body: '' };
  try {
    const parsed = JSON.parse(contentJson) as unknown;
    if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
      return { data: null, error: 'Nội dung bài học không phải đối tượng JSON hợp lệ.', body: '' };
    }
    const data = parsed as LessonContentData;
    return {
      data,
      error: typeof data.body === 'string' || (Array.isArray(data.blocks) && data.blocks.length > 0) ? null : 'Nội dung bài học chưa có trường văn bản (body).',
      body: typeof data.body === 'string' ? data.body : ''
    };
  } catch {
    return { data: null, error: 'Nội dung bài học bị lỗi định dạng JSON.', body: '' };
  }
}

export function isValidJsonText(text: string): boolean {
  try {
    JSON.parse(text);
    return true;
  } catch {
    return false;
  }
}

export function sourceLinkSubtitles(source: StagedSource, skillCode?: string, unitTitle?: string): string[] {
  const parts: string[] = [];
  if (source.skillId) parts.push(`Kỹ năng: ${skillCode ?? 'đã liên kết'}`);
  if (source.curriculumUnitId) parts.push(`Đơn vị: ${unitTitle ?? 'đã liên kết'}`);
  return parts;
}

export function getReadinessTone(status: string): BadgeTone {
  if (status === 'READY') return 'success';
  if (status === 'CONNECTED') return 'warning';
  return 'danger';
}

export function getReadinessLabel(status: string): string {
  if (status === 'READY') return 'Sẵn sàng';
  if (status === 'CONNECTED') return 'Kết nối một phần';
  if (status === 'BLOCKED') return 'Bị chặn';
  return status;
}

export const CODE_PATTERN = /^[A-Za-z0-9_-]{1,64}$/;
