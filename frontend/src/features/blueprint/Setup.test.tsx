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

  await user.click(screen.getByRole('button', { name: '+ Thêm trường còn thiếu' }));
  await user.type(screen.getByLabelText('Tên trường và khu vực'), 'THPT A');
  await user.click(screen.getByRole('button', { name: 'Tìm trên Google Maps' }));
  await user.click(await screen.findByRole('button', { name: /THPT A/ }));

  const mapsAttribution = container.querySelector('[translate="no"]');
  expect(mapsAttribution?.textContent).toBe('Google Maps');
  expect(await screen.findByLabelText('Tỉnh, thành phố')).toHaveValue('31');
  expect(screen.getByLabelText('Xã, phường')).toHaveValue('10525');
  expect(screen.getByLabelText('Địa chỉ đã xác nhận')).toHaveValue('');

  await user.type(screen.getByLabelText('Tên trường', { selector: 'input' }), 'THPT A');
  await user.type(screen.getByLabelText('Địa chỉ đã xác nhận'), 'Địa chỉ đối chiếu độc lập');
  await user.click(screen.getByRole('checkbox', { name: /đã đối chiếu độc lập/ }));
  await user.type(screen.getByPlaceholderText('Tuyển sinh lớp 10'), 'Kỳ thi');
  await user.type(screen.getByPlaceholderText('Toán'), 'Toán');
  await user.type(screen.getByPlaceholderText('Số văn bản hoặc đường dẫn công bố'), 'Quyết định 1');
  fireEvent.submit(screen.getByRole('button', { name: /Lưu hồ sơ nháp/ }).closest('form')!);

  expect(create).toHaveBeenCalledWith(expect.objectContaining({
    province: '31', ward: '10525', address: 'Địa chỉ đối chiếu độc lập', confirmSchoolData: true
  }));
});
