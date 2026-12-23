import { fireEvent, render, screen } from '@testing-library/react';
import { App } from 'antd';
import { expect, it, vi } from 'vitest';
import EditionsPage from './index';

const api = vi.hoisted(() => ({ access: vi.fn(), query: vi.fn() }));
vi.mock('@umijs/max', () => ({ useAccess: api.access }));
vi.mock('@/abp/proModules', () => ({ queryEditions: api.query }));
vi.mock('@/components/FeatureModal', () => ({
  default: ({ open, title }: { open: boolean; title: string }) =>
    open ? <span>{title}</span> : null,
}));

it('仅名称一列时直接检索，收回功能管理权限清理已选版本', async () => {
  api.access.mockReturnValue({ canManageEditionFeatures: true });
  api.query.mockResolvedValue({
    items: [{ id: 'edition-a', displayName: '标准版' }],
    totalCount: 1,
  });
  const page = () => (
    <App>
      <EditionsPage />
    </App>
  );
  const view = render(page());
  await screen.findByText('标准版');
  expect(screen.getByLabelText('搜索版本')).toBeVisible();
  expect(screen.queryByRole('button', { name: /筛\s*选/ })).toBeNull();
  fireEvent.click(screen.getByRole('button', { name: /功\s*能/ }));
  expect(screen.getByText('功能 - 标准版')).toBeVisible();
  api.access.mockReturnValue({});
  view.rerender(page());
  expect(screen.queryByText('功能 - 标准版')).toBeNull();
  api.access.mockReturnValue({ canManageEditionFeatures: true });
  view.rerender(page());
  expect(screen.queryByText('功能 - 标准版')).toBeNull();
  expect(api.query).toHaveBeenCalledOnce();
});
