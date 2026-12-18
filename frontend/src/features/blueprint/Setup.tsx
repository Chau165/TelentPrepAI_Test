import { useEffect, useState } from 'react';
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
  const [address, setAddress] = useState('');
  const [message, notify] = useState('');
  useEffect(() => {
    const timer = setTimeout(() => setTerm(query), 250);
    return () => clearTimeout(timer);
  }, [query]);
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
  async function lookup(id?: string) {
    notify('Đang tra cứu…');
    try {
      if (id) {
        const selectedPlace = await request<PlaceDetails>('/api/academic/flow/places?placeId=' + encodeURIComponent(id));
        confirm(selectedPlace);
        if (selectedPlace.locationSuggestion.provinceCode) {
          locate(selectedPlace.locationSuggestion.provinceCode);
          selectWard(selectedPlace.locationSuggestion.wardCode ?? '');
        } else selectWard('');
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
            <label>
              Xã, phường
              <select key={province} required name="ward" value={wardCode} onChange={(e) => selectWard(e.target.value)}>
                <option value="">Chọn xã/phường</option>
                {wards.data
                  ?.filter((w) => w.province === province)
                  .map((w) => (
                    <option key={w.code} value={w.code}>
                      {w.name} · {w.code}
                    </option>
                  ))}
              </select>
            </label>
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
