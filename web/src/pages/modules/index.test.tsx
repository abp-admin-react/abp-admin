vi.mock('ag-grid-react', () => import('@/../tests/gridTestDouble'));

import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App } from 'antd';
import { describe, expect, it, vi } from 'vitest';
import routes from '@/../config/routes';
import type { ManagedModule } from '@/abp/moduleManagement';
import getAccess from '@/access';
import english from '@/locales/en-US';
import chinese from '@/locales/zh-CN';
import traditionalChinese from '@/locales/zh-TW';
import ModulesPage from './index';

const mocks = vi.hoisted(() => ({
  locale: 'zh-CN' as 'zh-CN' | 'zh-TW' | 'en-US',
  getModules: vi.fn(),
  preview: vi.fn(),
  policies: undefined as Record<string, boolean> | undefined,
}));

type ConfigRoute = { path?: string; routes?: ConfigRoute[] };
function withChildren(items: ConfigRoute[]): ConfigRoute[] {
  return items.map(({ routes: children, ...route }) => ({
    ...route,
    ...(children && { children: withChildren(children) }),
  }));
}

vi.mock('@umijs/max', async () => ({
  matchRoutes: (await import('react-router-dom')).matchRoutes,
  useAppData: () => ({ clientRoutes: withChildren(routes) }),
  useAccess: () =>
    getAccess({
      grantedPolicies: {
        'AbpAdmin.ModuleManagement': true,
        ...(mocks.policies ?? {
          'AbpAdmin.ModuleManagement.Update': true,
          'SettingUi.ShowSettingPage': true,
        }),
      },
    }),
  useModel: () => ({ setInitialState: vi.fn() }),
  Link: ({ to, ...props }: React.ComponentProps<'a'> & { to: string }) => (
    <a href={to} {...props} />
  ),
  useIntl: () => ({
    locale: mocks.locale,
    formatMessage: (
      {
        id,
        defaultMessage,
      }: { id: keyof typeof english; defaultMessage: string },
      values?: Record<string, string>,
    ) => {
      const messages = {
        'zh-CN': chinese,
        'zh-TW': traditionalChinese,
        'en-US': english,
      }[mocks.locale];
      return (messages[id as keyof typeof messages] ?? defaultMessage).replace(
        /\{(\w+)\}/g,
        (_, key: string) => values?.[key] ?? '',
      );
    },
  }),
}));

vi.mock('@/abp/moduleManagement', () => ({
  getModuleManagement: mocks.getModules,
  previewModuleChange: mocks.preview,
  updateModuleManagement: vi.fn(),
}));

const modules: ManagedModule[] = [
  {
    id: 'Orders',
    displayName: 'Backend Orders',
    isEnabled: false,
    dependencies: ['Collection'],
    configurationPath: '/collection/orders?settings=rules',
    historyPath: null,
  },
  {
    id: 'Collection',
    displayName: 'Backend Payments',
    isEnabled: true,
    dependencies: [],
    configurationPath: null,
    historyPath: null,
  },
  {
    id: 'Chain',
    displayName: 'Backend Chain',
    isEnabled: true,
    dependencies: [],
    configurationPath: null,
    historyPath: null,
  },
  {
    id: 'Finance',
    displayName: 'Backend Finance',
    isEnabled: true,
    dependencies: [],
    configurationPath: null,
    historyPath: null,
  },
  {
    id: 'Risk',
    displayName: 'Risk Engine',
    isEnabled: true,
    dependencies: ['Collection'],
    configurationPath: null,
    historyPath: null,
  },
];

function renderModules() {
  render(
    <QueryClientProvider client={new QueryClient()}>
      <App>
        <ModulesPage />
      </App>
    </QueryClientProvider>,
  );
}

async function moduleLinks(
  module: ManagedModule,
  label: string,
  policies: Record<string, boolean>,
) {
  mocks.locale = 'en-US';
  mocks.policies = policies;
  mocks.getModules.mockResolvedValue({
    version: 1,
    initialized: true,
    modules: [module],
  });
  try {
    renderModules();
    const row = (await screen.findByRole('cell', { name: label })).closest(
      'tr',
    );
    if (!row) throw new Error('Module grid cell has no row');
    return within(row)
      .queryAllByRole('link')
      .map((link) => link.getAttribute('href'));
  } finally {
    mocks.policies = undefined;
  }
}

describe('module management localization', () => {
  it('独立提现管理和账簿审批可进入自己的配置与历史', async () => {
    mocks.locale = 'zh-CN';
    mocks.policies = {
      'AbpAdmin.Collection.WithdrawAdmin': true,
      'Finance.Adjust.Approve': true,
    };
    mocks.getModules.mockResolvedValue({
      version: 1,
      initialized: true,
      modules: modules.map((module) => {
        if (module.id === 'Chain') {
          return {
            ...module,
            configurationPath: '/web3/operations?settings=network',
            historyPath: '/web3/operations',
          };
        }
        if (module.id === 'Finance') {
          return { ...module, historyPath: '/finance/vouchers' };
        }
        return module;
      }),
    });
    try {
      renderModules();
      expect(
        await screen.findByRole('link', { name: '配置链上充提' }),
      ).toHaveAttribute('href', '/collection/withdrawals?settings=withdraw');
      expect(
        screen.getByRole('link', { name: '查看链上充提历史记录' }),
      ).toHaveAttribute('href', '/collection/withdrawals');
      expect(screen.getByRole('link', { name: /财务工作区/ })).toHaveAttribute(
        'href',
        '/finance/vouchers',
      );
      expect(screen.queryByRole('button', { name: '停用收款' })).toBeNull();
    } finally {
      mocks.policies = undefined;
    }
  });

  it.each([
    [
      'network',
      { 'AbpAdmin.Collection.Network.Admin': true },
      '/web3/operations?settings=network',
      '/operations/payments?view=deposits',
    ],
    [
      'settings',
      { 'SettingUi.ShowSettingPage': true },
      '/web3/operations?settings=chain-rules',
      undefined,
    ],
    [
      'deposit history',
      { 'AbpAdmin.Collection.Collections': true },
      undefined,
      '/operations/payments?view=deposits',
    ],
  ] as const)(
    '%s 角色只显示可打开的链网栏目',
    async (_, policies, configuration, history) => {
      const links = await moduleLinks(
        {
          ...modules[2],
          configurationPath: '/web3/operations?settings=network',
          historyPath: '/web3/operations',
        },
        'On-chain deposits and withdrawals',
        policies,
      );
      expect(links).toEqual([configuration, history].filter(Boolean));
    },
  );

  it.each([
    [{ 'SettingUi.ShowSettingPage': true }, false],
    [{ 'AbpAdmin.Collection.WithdrawAdmin': true }, true],
  ] as const)(
    '提现设置与历史各自使用页面权限（%s）',
    async (policies, history) => {
      const links = await moduleLinks(
        {
          ...modules[4],
          configurationPath: '/collection/withdrawals?settings=withdraw',
          historyPath: '/collection/withdrawals',
        },
        'Risk Engine',
        policies,
      );
      expect(links).toEqual([
        '/collection/withdrawals?settings=withdraw',
        ...(history ? ['/collection/withdrawals'] : []),
      ]);
    },
  );

  it('会计科目权限可以打开科目配置，概览统计仍需账本查看权限', async () => {
    const configurationPath = '/finance/overview?settings=accounts';
    const links = await moduleLinks(
      { ...modules[4], configurationPath, historyPath: '/finance/overview' },
      'Risk Engine',
      { 'Finance.Account.Manage': true },
    );
    expect(links).toEqual([configurationPath]);
  });

  it('只读设置可打开账户充值配置，充值历史仍需记录查看权限', async () => {
    const configurationPath = '/operations/payments?settings=deposit';
    const links = await moduleLinks(
      {
        ...modules[4],
        configurationPath,
        historyPath: '/operations/payments?view=deposits',
      },
      'Risk Engine',
      { 'SettingUi.ShowSettingPage': true },
    );
    expect(links).toEqual([configurationPath]);
  });

  it.each([
    [
      'granted',
      { 'BizTemplate.DataScopeDemo': true },
      '/biz-template/data-scope?mode=a#tab',
      '/biz-template/data-scope#history',
      2,
    ],
    [
      'ungranted',
      {},
      '/biz-template/data-scope',
      '/biz-template/data-scope',
      0,
    ],
    [
      'external and unknown',
      { 'BizTemplate.DataScopeDemo': true },
      '//other.example/biz-template/data-scope',
      '/uninstalled-extension',
      0,
    ],
  ] as const)(
    '第五个扩展沿用目标路由权限和部署的页面（%s）',
    async (_, policies, config, history, count) => {
      const links = await moduleLinks(
        {
          ...modules[4],
          isEnabled: false,
          configurationPath: config,
          historyPath: history,
        },
        'Risk Engine',
        policies,
      );
      expect(links).toEqual(count ? [config, history] : []);
    },
  );

  it.each([
    [
      'zh-CN',
      '订单',
      '收款',
      '链上充提',
      '财务工作区',
      '配置订单',
      '启用订单',
      '停用收款',
    ],
    [
      'zh-TW',
      '訂單',
      '收款',
      '鏈上充提',
      '財務工作區',
      '設定訂單',
      '啟用訂單',
      '停用收款',
    ],
    [
      'en-US',
      'Orders',
      'Payments',
      'On-chain deposits and withdrawals',
      'Finance workspace',
      'Configure Orders',
      'Enable Orders',
      'Disable Payments',
    ],
  ] as const)(
    '%s uses one localized name in the table, dependencies and confirmation',
    async (locale, orders, payments, chain, finance, configure, enableOrders, disablePayments) => {
      mocks.locale = locale;
      mocks.getModules.mockResolvedValue({
        version: 1,
        initialized: true,
        modules,
      });
      mocks.preview.mockImplementation(async ({ isEnabled }) =>
        isEnabled
          ? {
              version: 1,
              canApply: true,
              changes: [
                { moduleId: 'Orders', wasEnabled: false, isEnabled: true },
                { moduleId: 'Risk', wasEnabled: false, isEnabled: true },
              ],
              blockingModuleIds: [],
            }
          : {
              version: 1,
              canApply: false,
              changes: [],
              blockingModuleIds: ['Orders', 'Risk'],
            },
      );

      renderModules();

      const ordersCell = await screen.findByRole('cell', {
        name: orders,
      });
      const ordersRow = ordersCell.closest('tr');
      if (!ordersRow) throw new Error('订单模块单元格缺少所在行');
      expect(
        within(ordersRow).getByRole('cell', { name: payments }),
      ).toBeVisible();
      expect(screen.getByRole('cell', { name: chain })).toBeVisible();
      expect(screen.getByRole('cell', { name: finance })).toBeVisible();
      expect(screen.getByRole('cell', { name: 'Risk Engine' })).toBeVisible();
      expect(
        within(ordersRow).getByRole('link', { name: configure }),
      ).toBeVisible();

      fireEvent.click(
        within(ordersRow).getByRole('button', { name: enableOrders }),
      );
      const confirm = await screen.findByRole('dialog', { name: enableOrders });
      expect(
        within(confirm).getByText(
          (text, element) =>
            element?.tagName === 'LI' && text.startsWith(orders),
        ),
      ).toBeInTheDocument();
      expect(
        within(confirm).getByText(
          (text, element) =>
            element?.tagName === 'LI' && text.startsWith('Risk Engine'),
        ),
      ).toBeInTheDocument();
      fireEvent.click(
        within(confirm).getByRole('button', {
          name: locale === 'en-US' ? 'Cancel' : /取\s*消/,
        }),
      );
      await waitFor(() =>
        expect(screen.queryByRole('dialog', { name: enableOrders })).toBeNull(),
      );

      fireEvent.click(screen.getByRole('button', { name: disablePayments }));
      const blocked = await screen.findByRole('dialog', {
        name: disablePayments,
      });
      await waitFor(() =>
        expect(
          within(blocked).getByText(new RegExp(`${orders}.*Risk Engine`)),
        ).toBeInTheDocument(),
      );
    },
  );
});
