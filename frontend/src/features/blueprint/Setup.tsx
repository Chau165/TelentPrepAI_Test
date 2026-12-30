import { useEffect, useRef, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { academicApi, request } from '../../lib/academicApi';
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

type SelectOption = { value: string; label: string; searchText: string };

type SearchableSelectProps = {
  id: string;
  name: string;
  label: string;
  required?: boolean;
  value: string;
  placeholder: string;
  selectedLabel?: string;
  options: SelectOption[];
  maxVisible?: number;
  searchLabel: string;
  searchPlaceholder: string;
  listboxId: string;
  listboxLabel: string;
  emptyText: string;
  footer?: (matchedCount: number) => string;
  onSelect: (value: string) => void;
};

function SearchableSelect({
  id,
  name,
  label,
  required,
  value,
  placeholder,
  selectedLabel,
  options,
  maxVisible,
  searchLabel,
  searchPlaceholder,
  listboxId,
  listboxLabel,
  emptyText,
  footer,
  onSelect
}: SearchableSelectProps) {
  const [search, setSearch] = useState('');
  const [open, setOpen] = useState(false);
  const [activeIndex, setActiveIndex] = useState(0);
  const boxRef = useRef<HTMLDivElement>(null);
  const triggerRef = useRef<HTMLButtonElement>(null);
  const searchRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (!open) return;
    searchRef.current?.focus();
    const handleOutsideClick = (event: MouseEvent) => {
      if (boxRef.current && !boxRef.current.contains(event.target as Node)) {
        setOpen(false);
        setSearch('');
      }
    };
    document.addEventListener('mousedown', handleOutsideClick);
    return () => document.removeEventListener('mousedown', handleOutsideClick);
  }, [open]);

  useEffect(() => {
    setActiveIndex(0);
  }, [search, open, options.length]);

  useEffect(() => {
    setSearch('');
  }, [value]);

  const folded = foldText(search);
  const matched = folded ? options.filter((o) => foldText(o.searchText).includes(folded)) : options;
  const visible = maxVisible && matched.length > maxVisible ? matched.slice(0, maxVisible) : matched;
  const hint = footer?.(matched.length) ?? '';
  const activeOption = open ? visible[activeIndex] : undefined;

  const pick = (nextValue: string) => {
    onSelect(nextValue);
    setSearch('');
    setOpen(false);
    triggerRef.current?.focus();
  };

  return (
    <div className="bp-ward-field" ref={boxRef}>
      <label htmlFor={id}>{label}</label>
      <div className="bp-select-control">
        <input
          className="bp-sr-input"
          tabIndex={-1}
          aria-hidden="true"
          required={required}
          name={name}
          value={value}
          onChange={() => {}}
        />
        <button
          ref={triggerRef}
          id={id}
          type="button"
          role="combobox"
          aria-expanded={open}
          aria-haspopup="listbox"
          aria-controls={listboxId}
          className={`bp-select-trigger${selectedLabel ? '' : ' is-placeholder'}`}
          onClick={() =>
            setOpen((prev) => {
              if (prev) setSearch('');
              return !prev;
            })
          }
          onKeyDown={(e) => {
            if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
              e.preventDefault();
              setOpen(true);
            } else if (e.key === 'Escape') {
              setOpen(false);
              setSearch('');
            }
          }}
        >
          <span className="bp-select-value">{selectedLabel || placeholder}</span>
          <span className="bp-select-chevron" aria-hidden="true">
            ▾
          </span>
        </button>
        {open && (
          <div className="bp-select-menu">
            <div className="bp-select-search">
              <input
                ref={searchRef}
                type="search"
                aria-label={searchLabel}
                aria-activedescendant={activeOption ? `${listboxId}-opt-${activeIndex}` : undefined}
                placeholder={searchPlaceholder}
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                onKeyDown={(e) => {
                  if (e.key === 'Escape') {
                    e.preventDefault();
                    setOpen(false);
                    setSearch('');
                    triggerRef.current?.focus();
                  } else if (e.key === 'ArrowDown') {
                    e.preventDefault();
                    setActiveIndex((i) => Math.min(i + 1, Math.max(visible.length - 1, 0)));
                  } else if (e.key === 'ArrowUp') {
                    e.preventDefault();
                    setActiveIndex((i) => Math.max(i - 1, 0));
                  } else if (e.key === 'Enter') {
                    e.preventDefault();
                    if (visible[activeIndex]) pick(visible[activeIndex].value);
                  }
                }}
              />
            </div>
            <div id={listboxId} className="bp-select-list" role="listbox" aria-label={listboxLabel}>
              {visible.length === 0 ? (
                <p className="bp-select-empty">{emptyText}</p>
              ) : (
                visible.map((option, index) => (
                  <button
                    key={option.value}
                    id={`${listboxId}-opt-${index}`}
                    type="button"
                    role="option"
                    aria-selected={option.value === value}
                    className={`bp-select-option${option.value === value ? ' is-selected' : ''}${index === activeIndex ? ' is-active' : ''}`}
                    onMouseEnter={() => setActiveIndex(index)}
                    onClick={() => pick(option.value)}
                  >
                    {option.label}
                  </button>
                ))
              )}
            </div>
            {hint && <div className="bp-select-footer">{hint}</div>}
          </div>
        )}
      </div>
    </div>
  );
}

const options = Object.entries(levels).map(([id, name]) => (
  <option key={id} value={id}>
    {name}
  </option>
));

export function Setup({ create }: { create: (body: object) => void }) {
  const [query, search] = useState('');
  const [term, setTerm] = useState('');
  const [level, filter] = useState('');
  const [searchProvince, filterProvince] = useState('');
  const [resultsOpen, setResultsOpen] = useState(false);
  const [activeResult, setActiveResult] = useState(0);
  const [province, locate] = useState('');
  const [selected, select] = useState<Entry>();
  const [manual, setManual] = useState(false);
  const [schoolName, setSchoolName] = useState('');
  const [schoolLevel, setSchoolLevel] = useState('THPT');
  const [placeQuery, typePlace] = useState('');
  const [places, show] = useState<Place[]>([]);
  const [detail, confirm] = useState<PlaceDetails>();
  const [wardCode, selectWard] = useState('');
  const [address, setAddress] = useState('');
  const [message, notify] = useState('');
  const [trackId, selectTrack] = useState('');
  const [componentId, selectComponent] = useState('');
  const [curriculumVersionId, selectCurriculum] = useState('');
  const [examName, setExamName] = useState('');
  const [examYear, setExamYear] = useState(String(new Date().getFullYear()));
  const [subjectName, setSubjectName] = useState('');
  const [reference, setReference] = useState('');
  useEffect(() => {
    const timer = setTimeout(() => setTerm(query), 250);
    return () => clearTimeout(timer);
  }, [query]);
  const wards = useQuery({
    queryKey: ['flow-wards'],
    queryFn: () => request<Ward[]>('/api/academic/flow/wards'),
    staleTime: Infinity
  });
  const tracks = useQuery({ queryKey: ['academic-blueprint-tracks'], queryFn: academicApi.listTracks });
  const ruleSets = useQuery({ queryKey: ['academic-blueprint-rulesets'], queryFn: academicApi.listRuleSets });
  const subjects = useQuery({ queryKey: ['academic-blueprint-subjects'], queryFn: academicApi.listSubjects });
  const components = useQuery({
    queryKey: ['academic-blueprint-components', trackId],
    queryFn: () => academicApi.listComponents(trackId),
    enabled: !!trackId
  });
  const curricula = useQuery({
    queryKey: ['academic-blueprint-component-curricula', componentId],
    queryFn: () => academicApi.listComponentCurricula(componentId),
    enabled: !!componentId
  });
  const trackRows = Array.isArray(tracks.data) ? tracks.data : [];
  const ruleSetRows = Array.isArray(ruleSets.data) ? ruleSets.data : [];
  const subjectRows = Array.isArray(subjects.data) ? subjects.data : [];
  const componentRows = Array.isArray(components.data) ? components.data : [];
  const curriculumRows = Array.isArray(curricula.data) ? curricula.data : [];
  const selectedTrack = trackRows.find((track) => track.id === trackId);
  const selectedRuleSet = ruleSetRows.find((rule) => rule.id === selectedTrack?.ruleSetId);
  const selectedComponent = componentRows.find((component) => component.id === componentId);
  const selectedSubject = subjectRows.find((subject) => subject.id === selectedComponent?.subjectId);
  const cities = Array.from(new Map(wards.data?.map((w) => [w.province, w.city])));
  const schools = useQuery({
    queryKey: ['directory', term, level, searchProvince],
    queryFn: () =>
      request<Entry[]>('/api/academic/flow/schools?' + new URLSearchParams({ q: term, level, province: searchProvince }))
  });
  // Some source records have no province code. Fetch the same query without the
  // province filter so those records remain discoverable with explicit unknown metadata.
  const unlocatedSchools = useQuery({
    queryKey: ['directory-unlocated', term, level],
    queryFn: () => request<Entry[]>('/api/academic/flow/schools?' + new URLSearchParams({ q: term, level, province: '' })),
    enabled: !!searchProvince && !!term
  });
  const schoolResults = Array.from(new Map([
    ...(schools.data ?? []),
    ...(unlocatedSchools.data ?? []).filter((item) => !item.province)
  ].map((item) => [item.id, item])).values());
  const existing = selected && /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(selected.id);
  const provinceOptions: SelectOption[] = cities.map(([id, name]) => ({
    value: id,
    label: `${name} · ${id}`,
    searchText: `${name} ${id}`
  }));
  const selectedProvince = province ? provinceOptions.find((p) => p.value === province) : undefined;
  const provinceWards = province ? (wards.data ?? []).filter((w) => w.province === province) : (wards.data ?? []);
  const wardLabel = (w: Ward) => (province ? `${w.name} · ${w.code}` : `${w.name} · ${w.city} · ${w.code}`);
  const wardOptions: SelectOption[] = provinceWards.map((w) => ({
    value: w.code,
    label: wardLabel(w),
    searchText: `${w.name} ${w.code} ${province ? '' : w.city}`
  }));
  const selectedWard = wardCode ? wards.data?.find((w) => w.code === wardCode) : undefined;
  const chooseProvince = (code: string) => {
    if (code !== province) {
      locate(code);
      selectWard('');
    }
  };
  const chooseWard = (code: string) => {
    const picked = wards.data?.find((w) => w.code === code);
    if (!picked) return;
    selectWard(picked.code);
    if (picked.province !== province) locate(picked.province);
  };
  const chooseSchool = (item: Entry) => {
    select(item);
    setSchoolName(item.name);
    setSchoolLevel(item.level);
    setAddress(item.address ?? '');
    selectWard('');
    setManual(false);
    setResultsOpen(false);
    show([]);
    confirm(undefined);
    notify('');
    typePlace(item.name);
    if (/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(item.id)) locate(item.province || '');
    else locate('');
  };
  const wardFooter = (matchedCount: number) =>
    !province && matchedCount > MAX_UNFILTERED_WARDS
      ? `Hiển thị ${MAX_UNFILTERED_WARDS}/${matchedCount} xã/phường — gõ để tìm chính xác.`
      : !province && matchedCount > 0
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
        } else {
          selectWard('');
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
          name: schoolName,
          level: schoolLevel,
          province,
          confirmSchoolData: data.confirmSchoolData === 'on',
          trackId,
          componentId,
          curriculumVersionId,
          exam: selectedTrack?.name ?? data.exam,
          subject: selectedSubject?.name ?? data.subject,
          year: Number(data.year),
          grade: Number(data.grade)
        });
      }}
    >
      <section className="bp-school-picker" aria-labelledby="bp-school-heading">
        <div className="bp-section-heading"><span aria-hidden="true">1</span><div><h2 id="bp-school-heading">Chọn trường</h2><p>Tìm trong các trường đã lưu trong hệ thống hoặc thêm trường mới.</p></div></div>
        {!selected && !manual && <>
          <label htmlFor="bp-school-search">Tìm trường đã có trong hệ thống theo tên hoặc mã</label>
          <div className="bp-school-search-wrap">
            <input id="bp-school-search" role="combobox" aria-autocomplete="list" aria-expanded={resultsOpen} aria-controls="bp-school-results"
              aria-activedescendant={resultsOpen && schoolResults[activeResult] ? `bp-school-option-${activeResult}` : undefined}
              placeholder="Ví dụ: Nguyễn Thị Minh Khai hoặc mã trường" value={query}
              onFocus={() => setResultsOpen(!!term)}
              onChange={(e) => { search(e.target.value); setResultsOpen(true); setActiveResult(0); }}
              onKeyDown={(e) => {
                if (e.key === 'ArrowDown') { e.preventDefault(); setResultsOpen(true); setActiveResult((i) => Math.min(i + 1, Math.max(0, schoolResults.length - 1))); }
                else if (e.key === 'ArrowUp') { e.preventDefault(); setActiveResult((i) => Math.max(0, i - 1)); }
                else if (e.key === 'Enter' && resultsOpen && schoolResults[activeResult]) { e.preventDefault(); chooseSchool(schoolResults[activeResult]); }
                else if (e.key === 'Escape') setResultsOpen(false);
              }} />
            {query && <button className="bp-search-clear" type="button" aria-label="Xóa nội dung tìm trường" onClick={() => { search(''); setTerm(''); setResultsOpen(false); }}>×</button>}
            {resultsOpen && term && <div className="bp-school-results" id="bp-school-results" role="listbox" aria-label="Kết quả tìm trường">
              <div className="bp-school-filter-row">
                <label>Tỉnh/thành của trường
                  <select aria-label="Lọc trường theo tỉnh, thành phố" value={searchProvince} onChange={(e) => { filterProvince(e.target.value); setActiveResult(0); }}>
                    <option value="">Tất cả tỉnh thành</option>{cities.map(([id, name]) => <option key={id} value={id}>{name} · {id}</option>)}
                  </select>
                </label>
                <label>Cấp học
                  <select aria-label="Lọc trường theo cấp học" value={level} onChange={(e) => { filter(e.target.value); setActiveResult(0); }}>
                    <option value="">Mọi cấp</option>{options}
                  </select>
                </label>
                {(searchProvince || level) && <button type="button" className="bp-filter-clear" onClick={() => { filterProvince(''); filter(''); }}>Xóa bộ lọc</button>}
              </div>
              {query.trim() !== term.trim() || schools.isFetching || unlocatedSchools.isFetching ? <p className="bp-select-empty" role="status">Đang tìm trường…</p> : schoolResults.length ? schoolResults.map((item, index) => (
                <div key={item.id} id={`bp-school-option-${index}`} role="option" aria-selected={index === activeResult} tabIndex={-1}
                  className={`bp-school-result${index === activeResult ? ' is-active' : ''}`} onMouseEnter={() => setActiveResult(index)} onClick={() => chooseSchool(item)}>
                  <strong>{item.name}</strong><span>{item.level} · {item.province ? cities.find(([code]) => code === item.province)?.[1] ?? `Mã tỉnh ${item.province}` : 'Chưa xác định địa bàn trong dữ liệu nguồn'}</span>
                  {!item.province && searchProvince && <small>Không có mã tỉnh trong nguồn · hiển thị để bạn xác minh độc lập</small>}
                  <b>Chọn <span aria-hidden="true">↗</span></b>
                </div>
              )) : <p className="bp-select-empty">Không tìm thấy trường phù hợp. Bạn có thể xóa bộ lọc hoặc thêm trường mới.</p>}
              <div className="bp-school-footnote">Thông tin nguồn tham khảo chưa thay thế việc xác minh địa chỉ và địa giới.</div>
            </div>}
          </div>
          <div className="bp-school-mode-row"><span>Chưa thấy trường trong danh mục?</span><Button type="button" variant="secondary" onClick={() => { select(undefined); setManual(true); setSchoolName(query); setSchoolLevel(level || 'THPT'); show([]); confirm(undefined); notify(''); typePlace(query); setAddress(''); selectWard(''); }}>+ Thêm trường mới</Button></div>
          {schools.error && <p role="alert">{toUserMessage(schools.error)}</p>}
        </>}
        {(selected || manual) && <div className="bp-selected-school">
          <div><span className="bp-school-kicker">{manual ? 'TRƯỜNG MỚI' : existing ? 'ĐÃ CHỌN TRONG HỆ THỐNG' : 'NGUỒN THAM KHẢO · CẦN XÁC MINH'}</span><h3>{manual ? schoolName || 'Thông tin trường mới' : selected?.name}</h3>
            {!manual && <p>{selected?.level} · {selected?.province ? cities.find(([code]) => code === selected.province)?.[1] ?? `Mã tỉnh ${selected.province}` : 'Chưa xác định địa bàn trong dữ liệu nguồn'}</p>}
            {!manual && selected?.url && <a href={selected.url} target="_blank" rel="noreferrer">Nguồn {selected.provider ?? 'dữ liệu'}{selected.providerId ? ` · ${selected.providerId}` : ''} ↗</a>}
          </div><Button type="button" variant="secondary" onClick={() => { select(undefined); setManual(false); setSchoolName(''); setResultsOpen(!!query); }}>Đổi trường</Button>
        </div>}
      </section>
      {wards.error && <p role="alert">{toUserMessage(wards.error)}</p>}
      {(manual || (selected && !existing)) && (
        <section key={selected?.id ?? 'manual'}>
          <h3>{manual ? 'Thông tin trường mới' : 'Bổ sung và xác nhận thông tin'}</h3>
          <p>Đối chiếu độc lập địa chỉ và chọn đúng tỉnh, xã/phường trước khi lưu.</p>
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
          <div className="bp-fields bp-school-fields">
            <label>
              Tên trường
              <input required readOnly={!!selected} name="name" value={schoolName} onChange={(e) => setSchoolName(e.target.value)} />
            </label>
            <label>
              Cấp trường
              <select name="level" value={schoolLevel} onChange={(e) => setSchoolLevel(e.target.value)} disabled={!!selected}>
                {options}
              </select>
            </label>
            <SearchableSelect
              id="bp-province-select"
              name="province"
              label="Tỉnh, thành phố"
              required
              value={province}
              placeholder={wards.isLoading ? 'Đang tải tỉnh, thành phố…' : 'Chọn tỉnh, thành phố'}
              selectedLabel={selectedProvince?.label}
              options={provinceOptions}
              searchLabel="Tìm tỉnh, thành phố"
              searchPlaceholder="Gõ tên hoặc mã tỉnh/thành..."
              listboxId="bp-province-listbox"
              listboxLabel="Danh sách tỉnh, thành phố"
              emptyText={wards.isLoading ? 'Đang tải danh sách tỉnh, thành phố…' : 'Không tìm thấy tỉnh, thành phố phù hợp.'}
              onSelect={chooseProvince}
            />
            <SearchableSelect
              id="bp-ward-select"
              name="ward"
              label="Xã, phường"
              required
              value={wardCode}
              placeholder={wards.isLoading ? 'Đang tải xã/phường…' : 'Chọn xã/phường'}
              selectedLabel={selectedWard ? wardLabel(selectedWard) : undefined}
              options={wardOptions}
              maxVisible={province ? undefined : MAX_UNFILTERED_WARDS}
              searchLabel="Tìm xã, phường"
              searchPlaceholder="Gõ tên hoặc mã xã/phường..."
              listboxId="bp-ward-listbox"
              listboxLabel="Danh sách xã, phường"
              emptyText={wards.isLoading ? 'Đang tải danh sách xã/phường…' : 'Không tìm thấy xã/phường phù hợp.'}
              footer={wardFooter}
              onSelect={chooseWard}
            />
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
       <section className="bp-exam-section" aria-labelledby="bp-exam-heading">
       <div className="bp-section-heading"><span aria-hidden="true">2</span><div><h2 id="bp-exam-heading">Kỳ thi và quy chế</h2><p>Chọn cấu hình đã được Quản lý học thuật chuẩn bị ở Main Flow 1A.</p></div></div>
       <div className="bp-fields">
         <label>
           Track kỳ thi
            <select name="trackId" value={trackId} onChange={(e) => { selectTrack(e.target.value); selectComponent(''); selectCurriculum(''); }} disabled={tracks.isLoading} required={trackRows.length > 0}>
              <option value="">{tracks.isLoading ? 'Đang tải track…' : 'Chọn track đã cấu hình'}</option>
              {trackRows.map((track) => { const rs = ruleSetRows.find((rule) => rule.id === track.ruleSetId); return <option key={track.id} value={track.id}>{track.code} · {track.name}{rs ? ` · ${rs.academicYear} · ${rs.status}` : ''}</option>; })}
           </select>
         </label>
         <label>
           Component môn thi
            <select name="componentId" value={componentId} onChange={(e) => { selectComponent(e.target.value); selectCurriculum(''); }} disabled={!trackId || components.isLoading} required={componentRows.length > 0}>
              <option value="">{components.isLoading ? 'Đang tải component…' : 'Chọn component dùng lại'}</option>
              {componentRows.map((component) => <option key={component.id} value={component.id}>{component.code} · {component.name} · {component.examType} · {component.weight ?? '—'}× · {component.isRequired ? 'Bắt buộc' : 'Tùy chọn'}</option>)}
           </select>
         </label>
         <label>
           Curriculum của component
            <select name="curriculumVersionId" value={curriculumVersionId} onChange={(e) => selectCurriculum(e.target.value)} disabled={!componentId || curricula.isLoading} required={curriculumRows.some((curriculum) => curriculum.status === 'DRAFT')}>
              <option value="">{curricula.isLoading ? 'Đang tải curriculum…' : 'Chọn curriculum đã gắn'}</option>
              {curriculumRows.map((curriculum) => <option key={curriculum.curriculumVersionId} value={curriculum.curriculumVersionId} disabled={curriculum.status !== 'DRAFT'}>{curriculum.code} · {curriculum.name} (v{curriculum.versionNo}, {curriculum.status})</option>)}
            </select>
            {componentId && !curricula.isLoading && !curriculumRows.length && <small>Component chưa có curriculum mapping hoạt động.</small>}
            {componentId && !curricula.isLoading && curriculumRows.length > 0 && !curriculumRows.some((curriculum) => curriculum.status === 'DRAFT') && <small>Component chỉ có curriculum đã xuất bản; nội dung đó được tái sử dụng qua liên kết hiện có, không biên soạn thêm tại đây.</small>}
         </label>
         <label>
           Tên kỳ thi
            <input required name="exam" placeholder="Tuyển sinh lớp 10" value={selectedTrack?.name ?? examName} onChange={(e) => setExamName(e.target.value)} readOnly={!!selectedTrack} />
         </label>
         <label>
           Năm tuyển sinh
           <input
             required
             type="number"
             name="year"
             min="2020"
             max="2100"
              value={selectedRuleSet?.academicYear ?? examYear}
              onChange={(e) => setExamYear(e.target.value)}
              readOnly={!!selectedRuleSet}
           />
         </label>
         <label>
           Môn học
           <input required name="subject" placeholder="Toán" value={selectedSubject?.name ?? subjectName} onChange={(e) => setSubjectName(e.target.value)} readOnly={!!selectedSubject} />
         </label>
        <label>
          Khối lớp ôn tập
          <input required name="grade" type="number" min="1" max="12" defaultValue={9} />
        </label>
         <label className="bp-wide">
           Nguồn quy chế chính thức (không bắt buộc)
            <input name="reference" placeholder="Số văn bản hoặc đường dẫn công bố" value={selectedRuleSet?.sourceReference ?? reference} onChange={(e) => setReference(e.target.value)} readOnly={!!selectedRuleSet?.sourceReference} />
          <small>Nếu chưa có thông tin, bạn có thể để trống.</small>
        </label>
      </div>
      </section>
      <div className="bp-submit-row"><small>Hồ sơ nháp được lưu vào hệ thống; phê duyệt và xuất bản là bước riêng.</small><Button type="submit" disabled={!selected && !manual}>
        Lưu hồ sơ nháp và tiếp tục →
      </Button></div>
    </form>
  );
}
