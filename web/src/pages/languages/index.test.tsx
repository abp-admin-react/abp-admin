import { render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { postGridQuery } from '@/abp/gridQuery';
import Page from './index';

vi.mock('@/abp/gridQuery', () => ({ postGridQuery: vi.fn() }));

let mockAccess: Record<string, boolean> = {
  canManageLanguages: true,
  canCreateLanguages: true,
  canChangeDefaultLanguage: true,
};

vi.mock('@umijs/max', () => ({
  useAccess: () => mockAccess,
  useLocation: () => ({
    pathname: '/administration/localization/languages',
    search: '',
  }),
}));

vi.mock('@/abp/localizationAdmin', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/abp/localizationAdmin')>()),
  getLanguages: vi.fn(),
  createLanguage: vi.fn(),
  updateLanguage: vi.fn(),
  deleteLanguage: vi.fn(),
  setDefaultLanguage: vi.fn(),
}));

vi.mock('@ant-design/pro-components', async (original) => ({
  ...(await original<typeof import('@ant-design/pro-components')>()),
  PageContainer: ({ children }: any) => (
    <div data-testid="page-container">{children}</div>
  ),
  ModalForm: ({ children, title }: any) => (
    <div data-testid="modal-form" data-title={title}>
      {children}
    </div>
  ),
  ProFormText: ({ label }: any) => <input aria-label={label} />,
  ProFormSelect: ({ label }: any) => <select aria-label={label} />,
  ProFormSwitch: ({ label }: any) => (
    <input type="checkbox" aria-label={label} />
  ),
}));

const mockLanguages = {
  totalCount: 2,
  items: [
    {
      id: 'lang-1',
      cultureName: 'zh-Hans',
      uiCultureName: 'zh-Hans',
      displayName: 'Chinese (Simplified)',
      isEnabled: true,
      isDefault: true,
    },
    {
      id: 'lang-2',
      cultureName: 'en',
      uiCultureName: 'en',
      displayName: 'English',
      isEnabled: true,
      isDefault: false,
    },
  ],
};

describe('LanguagesPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mockAccess = {
      canManageLanguages: true,
      canCreateLanguages: true,
      canChangeDefaultLanguage: true,
    };
    vi.mocked(postGridQuery).mockResolvedValue(mockLanguages);
  });

  it('挂载即请求语言列表', async () => {
    render(<Page />);

    await waitFor(() => {
      expect(postGridQuery).toHaveBeenCalledTimes(1);
    });
  });

  it('首屏合并语言代码并展示启用及默认状态', async () => {
    render(<Page />);

    await screen.findByRole('row', { name: /Chinese.*zh-Hans.*启用.*默认/ });
    const columns = await screen.findAllByRole('columnheader');
    const titles = columns.map((c) => c.textContent?.trim());
    expect(titles).toEqual(['语言', '状态', '默认', '操作']);
  });

  it('有管理权限时显示「新增语言」按钮', async () => {
    render(<Page />);

    expect(await screen.findByText('新增语言')).toBeTruthy();
  });

  it('只有列表权限时隐藏「新增语言」', async () => {
    mockAccess = { canManageLanguages: true };
    render(<Page />);

    await screen.findByRole('searchbox');
    expect(screen.queryByText('新增语言')).toBeNull();
  });
});
