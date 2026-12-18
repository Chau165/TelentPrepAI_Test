import { useEffect, useRef, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { request } from '../../lib/academicApi';
import { Button } from '../../components/ui/primitives';
import { toUserMessage } from '../../lib/format';

type Entry = {
  id: string;
  name: string;
  area: string;
  address: string;
  province: string;
  level: string;
  url: string;
  updated: string;
  status: string;
  provider?: string;
  providerId?: string;
  version?: string;
};
type Ward = { province: string; city: string; code: string; name: string };
type Place = {
  id: string;
  displayName: { text: string };
  formattedAddress: string;
  attributions?: { provider: string }[];
};
type LocationCode = { code: string; name: string; provinceCode: string; provinceName: string };
type PlaceDetails = Place & {
  locationSuggestion: {
    provinceCode: string | null;
    wardCode: string | null;
    provinceCandidates: LocationCode[];
    wardCandidates: LocationCode[];
    ambiguous: boolean;
  };
};
const levels = { TH: 'Tiểu học', THCS: 'THCS', THPT: 'THPT', OTHER: 'Khác' };
const MAX_UNFILTERED_WARDS = 200;
const foldText = (value: string) =>
  value
    .toLowerCase()
    .replace(/đ/g, 'd')
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .trim();
const options = Object.entries(levels).map(([id, name]) => (
  <option key={id} value={id}>
    {name}
  </option>
));

export function Setup({ create }: { create: (body: object) => void }) {
  const [query, search] = useState('');
  const [term, setTerm] = useState('');
  const [level, filter] = useState('');
  const [province, locate] = useState('');
  const [selected, select] = useState<Entry>();
  const [manual, setManual] = useState(false);
  const [placeQuery, typePlace] = useState('');
  const [places, show] = useState<Place[]>([]);
  const [detail, confirm] = useState<PlaceDetails>();
  const [wardCode, selectWard] = useState('');
  const [wardSearch, setWardSearch] = useState('');
  const [wardOpen, setWardOpen] = useState(false);
  const [wardActiveIndex, setWardActiveIndex] = useState(0);
  const wardBoxRef = useRef<HTMLDivElement>(null);
  const wardTriggerRef = useRef<HTMLButtonElement>(null);
  const wardSearchRef = useRef<HTMLInputElement>(null);
  const [address, setAddress] = useState('');
  const [message, notify] = useState('');
  useEffect(() => {
    const timer = setTimeout(() => setTerm(query), 250);
    return () => clearTimeout(timer);
  }, [query]);
  useEffect(() => {
    if (!wardOpen) return;
    wardSearchRef.current?.focus();
    const handleOutsideClick = (event: MouseEvent) => {
      if (wardBoxRef.current && !wardBoxRef.current.contains(event.target as Node)) setWardOpen(false);
    };
    document.addEventListener('mousedown', handleOutsideClick);
    return () => document.removeEventListener('mousedown', handleOutsideClick);
  }, [wardOpen]);
  useEffect(() => {
    setWardActiveIndex(0);
  }, [wardSearch, province, wardOpen]);
  const wards = useQuery({
    queryKey: ['flow-wards'],
    queryFn: () => request<Ward[]>('/api/academic/flow/wards'),
    staleTime: Infinity
  });
  const cities = Array.from(new Map(wards.data?.map((w) => [w.province, w.city])));
  const schools = useQuery({
    queryKey: ['directory', term, level, province],
    queryFn: () =>
      request<Entry[]>('/api/academic/flow/schools?' + new URLSearchParams({ q: term, level, province }))
  });
  const existing = selected && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(selected.id);
  const foldedWardSearch = foldText(wardSearch);
  const provinceWards = province ? (wards.data ?? []).filter((w) => w.province === province) : (wards.data ?? []);
  const matchedWards = foldedWardSearch
    ? provinceWards.filter((w) => foldText(`${w.name} ${w.code} ${province ? '' : w.city}`).includes(foldedWardSearch))
    : provinceWards;
  const isWardListCapped = !province && matchedWards.length > MAX_UNFILTERED_WARDS;
  const visibleWards = isWardListCapped ? matchedWards.slice(0, MAX_UNFILTERED_WARDS) : matchedWards;
  const selectedWard = wardCode ? wards.data?.find((w) => w.code === wardCode) : undefined;
  const wardLabel = (w: Ward) => (province ? `${w.name} · ${w.code}` : `${w.name} · ${w.city} · ${w.code}`);
  const chooseWard = (picked: Ward) => {
    selectWard(picked.code);
    if (picked.province !== province) locate(picked.province);
    setWardSearch('');
    setWardOpen(false);
    wardTriggerRef.current?.focus();
  };
  const wardHint = isWardListCapped
    ? `Hiển thị ${MAX_UNFILTERED_WARDS}/${matchedWards.length} xã/phường — gõ để tìm chính xác.`
    : !province && matchedWards.length > 0
      ? 'Chọn xã/phường sẽ tự động điền tỉnh tương ứng.'
      : '';
  async function lookup(id?: string) {
    notify('Đang tra cứu…');
    try {
      if (id) {
        const selectedPlace = await request<PlaceDetails>('/api/academic/flow/places?placeId=' + encodeURIComponent(id));
        confirm(selectedPlace);
        if (selectedPlace.locationSuggestion.provinceCode) {
          locate(selectedPlace.locationSuggestion.provinceCode);
          selectWard(selectedPlace.locationSuggestion.wardCode ?? '');
          setWardSearch('');
        } else {
          selectWard('');
          setWardSearch('');
        }
      }
      else {
        confirm(undefined);
        const data = await request<{ places?: Place[] }>(
          '/api/academic/flow/places?query=' + encodeURIComponent(placeQuery.trim())
        );
        show(data.places ?? []);
        if (!data.places?.length) {
          notify('Không có gợi ý.');
          return;
        }
      }
      notify('');
    } catch (e) {
      notify(toUserMessage(e));
    }
  }
  return (
    <form
      onSubmit={(e) => {
        e.preventDefault();
        const data = Object.fromEntries(new FormData(e.currentTarget));
        create({
          ...data,
          schoolId: selected?.id,
          province,
          confirmSchoolData: data.confirmSchoolData === 'on',
          year: Number(data.year),
          grade: Number(data.grade)
        });
      }}
    >
      <h2>Chọn trường</h2>
      <div className="bp-fields">
        <label>
          Tìm theo tên hoặc mã
          <input
            placeholder="Ví dụ, THPT Nguyen Hue"
            value={query}
            onChange={(e) => {
              search(e.target.value);
              select(undefined);
              setManual(false);
            }}
          />
        </label>
        <label>
          Tỉnh, thành phố
          <select
            value={province}
            onChange={(e) => {
              locate(e.target.value);
              selectWard('');
              setWardSearch('');
              setWardOpen(false);
              if (existing) select(undefined);
            }}
          >
            <option value="">Tất cả tỉnh thành</option>
            {cities.map(([id, name]) => (
              <option key={id} value={id}>
                {name} · {id}
              </option>
            ))}
          </select>
        </label>
        <label>
          Cấp học
          <select
            value={level}
            onChange={(e) => {
              filter(e.target.value);
              select(undefined);
            }}
          >
            <option value="">Mọi cấp</option>
            {options}
          </select>
        </label>
      </div>
      {(schools.error || wards.error) && <p role="alert">{toUserMessage(schools.error || wards.error)}</p>}
      <label>
        Danh mục trường {schools.isFetching ? '· Đang tìm…' : ''}
        <select
          value={selected?.id ?? ''}
          onChange={(e) => {
            const item = schools.data?.find((s) => s.id === e.target.value);
            select(item);
            setAddress(item?.address ?? '');
            selectWard('');
            setWardSearch('');
            setWardOpen(false);
            setManual(false);
            show([]);
            confirm(undefined);
            notify('');
            typePlace(item?.name ?? query);
            if (item?.province) locate(item.province);
          }}
        >
          <option value="">{schools.data?.length ? 'Chọn trường phù hợp' : 'Chưa có kết quả'}</option>
          {schools.data?.map((s) => (
            <option key={s.id} value={s.id}>
              {[s.name, s.address, s.area, s.provider, s.status, s.id].filter(Boolean).join(' · ')}
            </option>
          ))}
        </select>
      </label>
      <div className="bp-bar">
        <small>
          Danh mục có giới hạn · {selected?.status ?? 'UNVERIFIED'} · Tình trạng này không phải kiểm định hay công nhận chất lượng.
        </small>
        <Button
          variant="secondary"
          onClick={() => {
            select(undefined);
            setManual(true);
            show([]);
            confirm(undefined);
            notify('');
            typePlace(query);
            setAddress('');
            selectWard('');
            setWardSearch('');
            setWardOpen(false);
          }}
        >
          + Thêm trường còn thiếu
        </Button>
      </div>
      {selected?.url && (
        <a href={selected.url} target="_blank" rel="noreferrer">
          {selected.provider ?? 'Nguồn dữ liệu'} · {selected.updated?.slice(0, 10)} · {selected.version ?? ''} ↗
        </a>
      )}
      {(manual || (selected && !existing)) && (
        <section key={selected?.id ?? 'manual'}>
          <h3>Xác nhận thông tin trường</h3>
          <p>Chọn tỉnh ở trên và xác nhận xã/phường theo danh mục 2025. Mã trường nội bộ được tạo riêng.</p>
          <details>
            <summary>Tra cứu tham khảo trên Google Maps</summary>
            <label>
              Tên trường và khu vực
              <input value={placeQuery} maxLength={200} onChange={(e) => typePlace(e.target.value)} />
            </label>
            <Button
              variant="secondary"
              disabled={!placeQuery.trim() || message === 'Đang tra cứu…'}
              onClick={() => lookup()}
            >
              Tìm trên Google Maps
            </Button>
            <p role="status">{message}</p>
            {places.map((p) => (
              <button className="bp-result" key={p.id} onClick={() => lookup(p.id)} type="button">
                {p.displayName.text} · {p.formattedAddress}{' '}
                {p.attributions?.map((a) => a.provider).join(', ')}
              </button>
            ))}
            {detail && (
              <div>
                <p>
                  <strong>{detail.displayName.text}</strong> · {detail.formattedAddress}{' '}
                  {detail.attributions?.map((a) => a.provider).join(', ')}
                </p>
                {detail.locationSuggestion.ambiguous && (
                  <p role="alert">Google Maps có nhiều khớp địa giới. Hãy chọn tỉnh và xã/phường độc lập từ danh mục bên dưới.</p>
                )}
                {!detail.locationSuggestion.ambiguous && !detail.locationSuggestion.provinceCode && (
                  <p role="status">Không có khớp địa giới duy nhất. Hãy chọn tỉnh và xã/phường thủ công.</p>
                )}
                {detail.locationSuggestion.wardCandidates.length > 0 && (
                  <small>
                    Gợi ý đối chiếu từ danh mục hành chính độc lập{' '}
                    {detail.locationSuggestion.wardCandidates.map((w) => `${w.name} · ${w.code}`).join(' / ')}
                  </small>
                )}
              </div>
            )}
            <small>
              <span translate="no">Google Maps</span> ·{' '}
              <a href="https://maps.google.com/help/terms_maps/" target="_blank" rel="noreferrer">
                Điều khoản
              </a>{' '}
              ·{' '}
              <a href="https://policies.google.com/privacy" target="_blank" rel="noreferrer">
                Quyền riêng tư
              </a>{' '}
              · Chỉ tham khảo. Nhập địa chỉ từ nguồn độc lập đã được xác nhận.
            </small>
          </details>
          <div className="bp-fields">
            <label>
              Tên trường
              <input required readOnly={!!selected} name="name" defaultValue={selected?.name || query} />
            </label>
            <label>
              Cấp trường
              <select name="level" defaultValue={selected?.level || level || 'THPT'}>
                {selected ? <option value={selected.level}>{selected.level}</option> : options}
              </select>
            </label>
            <div className="bp-ward-field" ref={wardBoxRef}>
              <label htmlFor="bp-ward-select">Xã, phường</label>
              <div className="bp-select-control">
                <input
                  className="bp-sr-input"
                  tabIndex={-1}
                  aria-hidden="true"
                  required
                  name="ward"
                  value={wardCode}
                  onChange={() => {}}
                />
                <button
                  ref={wardTriggerRef}
                  id="bp-ward-select"
                  type="button"
                  role="combobox"
                  aria-expanded={wardOpen}
                  aria-haspopup="listbox"
                  aria-controls="bp-ward-listbox"
                  className={`bp-select-trigger${selectedWard ? '' : ' is-placeholder'}`}
                  onClick={() => setWardOpen((open) => !open)}
                  onKeyDown={(e) => {
                    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
                      e.preventDefault();
                      setWardOpen(true);
                    } else if (e.key === 'Escape') {
                      setWardOpen(false);
                    }
                  }}
                >
                  <span className="bp-select-value">
                    {selectedWard ? wardLabel(selectedWard) : wards.isLoading ? 'Đang tải xã/phường…' : 'Chọn xã/phường'}
                  </span>
                  <span className="bp-select-chevron" aria-hidden="true">
                    ▾
                  </span>
                </button>
                {wardOpen && (
                  <div className="bp-select-menu">
                    <div className="bp-select-search">
                      <input
                        ref={wardSearchRef}
                        type="search"
                        aria-label="Tìm xã, phường"
                        placeholder="Gõ tên hoặc mã xã/phường..."
                        value={wardSearch}
                        onChange={(e) => setWardSearch(e.target.value)}
                        onKeyDown={(e) => {
                          if (e.key === 'Escape') {
                            e.preventDefault();
                            setWardOpen(false);
                            wardTriggerRef.current?.focus();
                          } else if (e.key === 'ArrowDown') {
                            e.preventDefault();
                            setWardActiveIndex((i) => Math.min(i + 1, Math.max(visibleWards.length - 1, 0)));
                          } else if (e.key === 'ArrowUp') {
                            e.preventDefault();
                            setWardActiveIndex((i) => Math.max(i - 1, 0));
                          } else if (e.key === 'Enter') {
                            e.preventDefault();
                            const picked = visibleWards[wardActiveIndex];
                            if (picked) chooseWard(picked);
                          }
                        }}
                      />
                    </div>
                    <div id="bp-ward-listbox" className="bp-select-list" role="listbox" aria-label="Danh sách xã, phường">
                      {visibleWards.length === 0 ? (
                        <p className="bp-select-empty">
                          {wards.isLoading ? 'Đang tải danh sách xã/phường…' : 'Không tìm thấy xã/phường phù hợp.'}
                        </p>
                      ) : (
                        visibleWards.map((w, index) => (
                          <button
                            key={w.code}
                            type="button"
                            role="option"
                            aria-selected={w.code === wardCode}
                            className={`bp-select-option${w.code === wardCode ? ' is-selected' : ''}${index === wardActiveIndex ? ' is-active' : ''}`}
                            onMouseEnter={() => setWardActiveIndex(index)}
                            onClick={() => chooseWard(w)}
                          >
                            {wardLabel(w)}
                          </button>
                        ))
                      )}
                    </div>
                    {wardHint && <div className="bp-select-footer">{wardHint}</div>}
                  </div>
                )}
              </div>
            </div>
          </div>
          <label>
            Địa chỉ đã xác nhận
            <input required name="address" value={address} onChange={(e) => setAddress(e.target.value)} />
          </label>
          <label className="bp-wide">
            <input required name="confirmSchoolData" type="checkbox" />
            Tôi là Quản lý học thuật và đã đối chiếu độc lập tên trường cùng mã địa giới trước khi lưu.
          </label>
          <small>
            Open Admin Data ·{' '}
            <a href="https://github.com/open-admin-data/vietnam-administrative-divisions">
              Mã và tên đơn vị hành chính
            </a>{' '}
            · <a href="https://creativecommons.org/licenses/by/4.0/">CC BY 4.0</a>
          </small>
        </section>
      )}
      <h2>Kỳ thi và quy chế</h2>
      <div className="bp-fields">
        <label>
          Tên kỳ thi
          <input required name="exam" placeholder="Tuyển sinh lớp 10" />
        </label>
        <label>
          Năm tuyển sinh
          <input
            required
            type="number"
            name="year"
            min="2020"
            max="2100"
            defaultValue={new Date().getFullYear()}
          />
        </label>
        <label>
          Môn học
          <input required name="subject" placeholder="Toán" />
        </label>
        <label>
          Khối lớp ôn tập
          <input required name="grade" type="number" min="1" max="12" defaultValue={9} />
        </label>
        <label className="bp-wide">
          Nguồn quy chế chính thức
          <input required name="reference" placeholder="Số văn bản hoặc đường dẫn công bố" />
        </label>
      </div>
      <Button type="submit" disabled={!selected && !manual}>
        Lưu hồ sơ nháp và tiếp tục →
      </Button>
    </form>
  );
}
