import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { expect, it, vi } from 'vitest';
import { Setup } from './Setup';

it('chỉ gợi ý mã địa giới sau khi chọn địa điểm và yêu cầu xác nhận độc lập trước khi lưu', async () => {
  const user = userEvent.setup();
  const create = vi.fn();
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
    const url = String(input);
    const data = url.includes('/wards')
      ? [{ province: '31', city: 'Hải Phòng', code: '10525', name: 'Hải Dương' }]
      : url.includes('/schools')
        ? []
        : url.includes('placeId=')
          ? {
              id: 'google-place-123', displayName: { text: 'THPT A' }, formattedAddress: 'Địa chỉ Google chỉ xem tạm',
              attributions: [{ provider: 'Google' }],
              locationSuggestion: {
                provinceCode: '31', wardCode: '10525', ambiguous: false,
                provinceCandidates: [{ code: '31', name: 'Hải Phòng', provinceCode: '31', provinceName: 'Hải Phòng' }],
                wardCandidates: [{ code: '10525', name: 'Hải Dương', provinceCode: '31', provinceName: 'Hải Phòng' }]
              }
            }
          : { places: [{ id: 'google-place-123', displayName: { text: 'THPT A' }, formattedAddress: 'Địa chỉ Google chỉ xem tạm' }] };
    return new Response(JSON.stringify(data), { status: 200 });
  }));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const { container } = render(<QueryClientProvider client={client}><Setup create={create} /></QueryClientProvider>);

  await user.click(screen.getByRole('button', { name: '+ Thêm trường mới' }));
  await user.type(screen.getByLabelText('Tên trường và khu vực'), 'THPT A');
  await user.click(screen.getByRole('button', { name: 'Tìm trên Google Maps' }));
  await user.click(await screen.findByRole('button', { name: /THPT A/ }));

  const mapsAttribution = container.querySelector('[translate="no"]');
  expect(mapsAttribution?.textContent).toBe('Google Maps');
  expect(await screen.findByLabelText('Tỉnh, thành phố')).toHaveTextContent('Hải Phòng · 31');
  expect(screen.getByLabelText('Xã, phường')).toHaveTextContent('Hải Dương · 10525');
  expect(screen.getByLabelText('Địa chỉ đã xác nhận')).toHaveValue('');

  await user.type(screen.getByLabelText('Tên trường', { selector: 'input' }), 'THPT A');
  await user.type(screen.getByLabelText('Địa chỉ đã xác nhận'), 'Địa chỉ đối chiếu độc lập');
  await user.click(screen.getByRole('checkbox', { name: /đã đối chiếu độc lập/ }));
  await user.type(screen.getByPlaceholderText('Tuyển sinh lớp 10'), 'Kỳ thi');
  await user.type(screen.getByPlaceholderText('Toán'), 'Toán');
  await user.click(screen.getByRole('button', { name: /Lưu hồ sơ nháp/ }));

  expect(create).toHaveBeenCalledWith(expect.objectContaining({
    province: '31', ward: '10525', address: 'Địa chỉ đối chiếu độc lập', confirmSchoolData: true, reference: ''
  }));
});

it('hiển thị xã/phường ngay cả khi chưa chọn tỉnh, lọc theo ô tìm kiếm không dấu và tự điền tỉnh tương ứng', async () => {
  const user = userEvent.setup();
  const create = vi.fn();
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
    const url = String(input);
    const data = url.includes('/wards')
      ? [
          { province: '01', city: 'Hà Nội', code: '00004', name: 'Phường Ba Đình' },
          { province: '31', city: 'Hải Phòng', code: '10525', name: 'Phường Hải Dương' }
        ]
      : [];
    return new Response(JSON.stringify(data), { status: 200 });
  }));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><Setup create={create} /></QueryClientProvider>);

  await user.click(screen.getByRole('button', { name: '+ Thêm trường mới' }));

  const wardTrigger = screen.getByRole('combobox', { name: 'Xã, phường' });
  expect(screen.queryByRole('searchbox', { name: 'Tìm xã, phường' })).toBeNull();
  await user.click(wardTrigger);

  expect(await screen.findByRole('option', { name: /Phường Ba Đình · Hà Nội · 00004/ })).toBeInTheDocument();
  expect(screen.getByRole('option', { name: /Phường Hải Dương · Hải Phòng · 10525/ })).toBeInTheDocument();

  const wardSearch = screen.getByRole('searchbox', { name: 'Tìm xã, phường' });
  expect(wardSearch).toHaveFocus();
  await user.type(wardSearch, 'hai duong');
  expect(screen.queryByRole('option', { name: /Phường Ba Đình/ })).toBeNull();
  expect(screen.getByRole('option', { name: /Phường Hải Dương · Hải Phòng · 10525/ })).toBeInTheDocument();

  await user.click(screen.getByRole('option', { name: /Phường Hải Dương · Hải Phòng · 10525/ }));
  expect(screen.queryByRole('searchbox', { name: 'Tìm xã, phường' })).toBeNull();
  expect(screen.getByLabelText('Tỉnh, thành phố')).toHaveTextContent('Hải Phòng · 31');
  expect(wardTrigger).toHaveTextContent('Phường Hải Dương · 10525');

  await user.type(screen.getByLabelText('Tên trường', { selector: 'input' }), 'THPT B');
  await user.type(screen.getByLabelText('Địa chỉ đã xác nhận'), 'Số 1 Phố Test');
  await user.click(screen.getByRole('checkbox', { name: /đã đối chiếu độc lập/ }));
  await user.type(screen.getByPlaceholderText('Tuyển sinh lớp 10'), 'Kỳ thi');
  await user.type(screen.getByPlaceholderText('Toán'), 'Toán');
  await user.type(screen.getByPlaceholderText('Số văn bản hoặc đường dẫn công bố'), 'QĐ 2');
  fireEvent.submit(screen.getByRole('button', { name: /Lưu hồ sơ nháp/ }).closest('form')!);

  expect(create).toHaveBeenCalledWith(expect.objectContaining({
    province: '31', ward: '10525', address: 'Số 1 Phố Test', confirmSchoolData: true
  }));
});

it('tìm không dấu và chọn trường DB bằng bàn phím mà không yêu cầu xác minh tạo mới', async () => {
  const user = userEvent.setup();
  const create = vi.fn();
  const schoolId = 'f32827bc-cbdd-420f-9113-79e3e07a64e1';
  const fetchMock = vi.fn(async (input: RequestInfo | URL) => {
    const url = new URL(String(input), 'http://localhost');
    const data = url.pathname.endsWith('/wards')
      ? [{ province: '79', city: 'Thành phố Hồ Chí Minh', code: '76001', name: 'Phường Bến Nghé' }]
      : [{ id: schoolId, name: 'Trường THPT Nguyễn Thị Minh Khai', address: 'Địa chỉ nội bộ', area: '', province: '79', level: 'THPT', url: '', updated: '', status: 'VERIFIED' }];
    return new Response(JSON.stringify(data), { status: 200 });
  });
  vi.stubGlobal('fetch', fetchMock);
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><Setup create={create} /></QueryClientProvider>);

  const search = screen.getByRole('combobox', { name: 'Tìm trường đã có trong hệ thống theo tên hoặc mã' });
  await user.type(search, 'Nguyen Thi Minh Khai');
  await user.selectOptions(await screen.findByRole('combobox', { name: 'Lọc trường theo tỉnh, thành phố' }), '79');
  expect(await screen.findByText('Trường THPT Nguyễn Thị Minh Khai')).toBeInTheDocument();

  search.focus();
  await user.keyboard('{ArrowDown}{Enter}');
  expect(screen.getByText('ĐÃ CHỌN TRONG HỆ THỐNG')).toBeInTheDocument();
  expect(screen.queryByLabelText('Địa chỉ đã xác nhận')).toBeNull();
  expect(screen.queryByRole('listbox', { name: 'Kết quả tìm trường' })).toBeNull();
  await user.type(screen.getByPlaceholderText('Tuyển sinh lớp 10'), 'Thi tuyển sinh');
  await user.type(screen.getByPlaceholderText('Toán'), 'Toán');
  await user.type(screen.getByPlaceholderText('Số văn bản hoặc đường dẫn công bố'), 'QĐ nội bộ');
  fireEvent.submit(screen.getByRole('button', { name: /Lưu hồ sơ nháp/ }).closest('form')!);
  expect(create).toHaveBeenCalledWith(expect.objectContaining({ schoolId, name: 'Trường THPT Nguyễn Thị Minh Khai', confirmSchoolData: false }));
  expect(fetchMock).toHaveBeenCalled();
});

it('cho phép tìm kiếm tỉnh/thành phố không dấu hoặc theo mã và reset xã/phường khi đổi tỉnh', async () => {
  const user = userEvent.setup();
  const create = vi.fn();
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL) => {
    const url = String(input);
    const data = url.includes('/wards')
      ? [
          { province: '01', city: 'Hà Nội', code: '00004', name: 'Phường Ba Đình' },
          { province: '22', city: 'Quảng Ninh', code: '06673', name: 'Phường Hồng Gai' }
        ]
      : [];
    return new Response(JSON.stringify(data), { status: 200 });
  }));
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><Setup create={create} /></QueryClientProvider>);

  await user.click(screen.getByRole('button', { name: '+ Thêm trường mới' }));

  const provinceTrigger = screen.getByRole('combobox', { name: 'Tỉnh, thành phố' });
  expect(screen.queryByRole('searchbox', { name: 'Tìm tỉnh, thành phố' })).toBeNull();
  await user.click(provinceTrigger);

  const provinceSearch = screen.getByRole('searchbox', { name: 'Tìm tỉnh, thành phố' });
  expect(provinceSearch).toHaveFocus();
  await user.type(provinceSearch, 'quang ninh');
  expect(screen.queryByRole('option', { name: /Hà Nội/ })).toBeNull();
  await user.click(screen.getByRole('option', { name: /Quảng Ninh · 22/ }));
  expect(provinceTrigger).toHaveTextContent('Quảng Ninh · 22');

  const wardTrigger = screen.getByRole('combobox', { name: 'Xã, phường' });
  await user.click(wardTrigger);
  expect(await screen.findByRole('option', { name: /Phường Hồng Gai · 06673/ })).toBeInTheDocument();
  expect(screen.queryByRole('option', { name: /Phường Ba Đình/ })).toBeNull();
  await user.click(screen.getByRole('option', { name: /Phường Hồng Gai · 06673/ }));
  expect(wardTrigger).toHaveTextContent('Phường Hồng Gai · 06673');

  await user.click(provinceTrigger);
  await user.type(screen.getByRole('searchbox', { name: 'Tìm tỉnh, thành phố' }), '01');
  await user.keyboard('{Enter}');
  expect(provinceTrigger).toHaveTextContent('Hà Nội · 01');
  expect(wardTrigger).toHaveTextContent('Chọn xã/phường');
});
