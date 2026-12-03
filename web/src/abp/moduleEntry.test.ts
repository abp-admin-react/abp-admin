import { describe, expect, it, vi } from 'vitest';
import getAccess from '@/access';
import { type ModulePageEntries, resolveModuleEntry } from './moduleEntry';

vi.mock('@umijs/max', async () => ({
  matchRoutes: (await import('react-router-dom')).matchRoutes,
}));

const entries = {
  '?settings=review': [
    { access: 'canManageBizDataScopeDemo', to: '/risk?settings=review' },
    { access: 'canManageBizDataScopeDemo', to: '//other.example/audit' },
    { access: 'canManageBizDataScopeDemo', to: '/uninstalled' },
    { access: 'canManageBizDataScopeDemo', to: '/records/7#review' },
  ],
} satisfies ModulePageEntries;

const routes = [
  {
    id: 'risk',
    element: null,
    path: '/risk',
    access: 'canManageBizDataScopeDemo',
    moduleEntries: entries,
  },
  {
    id: 'records',
    element: null,
    path: '/records',
    access: 'canViewOrders',
    children: [
      {
        id: 'record',
        element: null,
        path: ':id',
        access: 'canViewDataDictionary',
      },
    ],
  },
  { id: 'callback', element: null, path: '/user/callback' },
  { id: 'not-found', element: null, path: '/*' },
];

const policies = {
  'BizTemplate.DataScopeDemo': true,
  'AbpAdmin.Ordering.Orders': true,
  'EasyAbp.Abp.DataDictionary.DataDictionary': true,
};

describe('module entry resolution', () => {
  it('按序跳过循环、站外和未装配候选，并保留动态页的锚点', () => {
    expect(
      resolveModuleEntry(
        '/risk?settings=review',
        routes,
        getAccess({ grantedPolicies: policies }),
      ),
    ).toBe('/records/7#review');
  });

  it('退回的目标须同时通过祖先、页面及当前宿租的访问条件', () => {
    for (const state of [
      { grantedPolicies: { ...policies, 'AbpAdmin.Ordering.Orders': false } },
      {
        grantedPolicies: {
          ...policies,
          'EasyAbp.Abp.DataDictionary.DataDictionary': false,
        },
      },
      { grantedPolicies: policies, currentTenant: { isAvailable: true } },
    ]) {
      expect(
        resolveModuleEntry('/risk?settings=review', routes, getAccess(state)),
      ).toBeUndefined();
    }
  });

  it('公共回调、兜底路由和未声明的受限栏目不出现在管理入口', () => {
    for (const path of [
      '/user/callback',
      '/missing-page',
      '/risk?settings=other',
    ]) {
      expect(
        resolveModuleEntry(
          path,
          routes,
          getAccess({ grantedPolicies: policies }),
        ),
      ).toBeUndefined();
    }
  });
});
