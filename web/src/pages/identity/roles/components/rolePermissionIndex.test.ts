import { describe, expect, it } from 'vitest';
import type {
  PermissionGroup,
  RoleMenuVisibility,
  RolePermissionMenu,
} from '@/abp/permissions';
import {
  affectedMenus,
  buildPermissionIndex,
  entryStatus,
} from './rolePermissionIndex';
import { buildPermissionNavigation } from './rolePermissionNavigation';

const groups: PermissionGroup[] = [
  {
    name: 'Orders',
    displayName: '订单',
    permissions: [
      { name: 'Read', displayName: '查看', isGranted: true },
      {
        name: 'Edit',
        displayName: '修改',
        isGranted: false,
        parentName: 'Read',
      },
      { name: 'Audit', displayName: '审核', isGranted: true },
    ],
  },
];

const visibility: RoleMenuVisibility = {
  requiredPermissionName: 'Read',
  anyPermissionNames: ['Edit', 'Audit'],
  hasOtherConditions: false,
};

function menu(
  id: string,
  fields: Partial<RolePermissionMenu> = {},
): RolePermissionMenu {
  return {
    id,
    title: id,
    path: null,
    name: null,
    icon: null,
    templateKey: null,
    isCustomTitle: true,
    permissionNames: [],
    children: [],
    ...fields,
  };
}

function index(menus?: RolePermissionMenu[], source = groups) {
  const navigation = buildPermissionNavigation(
    source,
    menus,
    (_, title) => title,
    true,
  );
  return buildPermissionIndex(source, navigation);
}

describe('角色菜单显示条件', () => {
  const { byName } = index();

  it('缺少显示规则与存在空规则含义不同', () => {
    expect(entryStatus(undefined, byName)).toBeUndefined();
    expect(
      entryStatus(
        { ...visibility, requiredPermissionName: null, anyPermissionNames: [] },
        byName,
      ),
    ).toBe('未设入口权限');
  });

  it.each([
    { hasOtherConditions: true },
    { requiredPermissionName: 'Unknown' },
    { anyPermissionNames: ['Audit', 'Unknown'] },
  ])('条件不完整时不推断访问权 %j', (rule) => {
    expect(entryStatus({ ...visibility, ...rule }, byName)).toBe(
      '另有显示条件',
    );
  });

  it.each([
    [true, false, true, '已满足'],
    [false, true, true, '未满足'],
    [true, false, false, '未满足'],
    [true, true, false, '已满足'],
  ] as const)(
    '必需授权 %s，任选修改 %s、审核 %s',
    (read, edit, audit, status) => {
      const changes = new Map([
        ['Read', read],
        ['Edit', edit],
        ['Audit', audit],
      ]);
      expect(entryStatus(visibility, byName, changes)).toBe(status);
      expect(entryStatus(visibility, byName)).toBe('已满足');
    },
  );

  it('只配置任选条件时不强制父权限', () => {
    expect(
      entryStatus(
        { ...visibility, requiredPermissionName: null },
        byName,
        new Map([['Read', false]]),
      ),
    ).toBe('已满足');
  });

  it('只配置必需项时允许空任选列表', () => {
    expect(entryStatus({ ...visibility, anyPermissionNames: [] }, byName)).toBe(
      '已满足',
    );
  });
});

describe('并发菜单变更与角色草稿', () => {
  const pending = new Map([['Edit', false]]);
  const page = menu('orders', {
    permissionNames: ['Read', 'Edit'],
    primaryPermissionNames: ['Read', 'Edit'],
    path: '/orders',
    visibility,
  });
  const original = affectedMenus([page], pending);

  it.each([
    { title: '新的标题' },
    { path: '/invoices' },
    { permissionNames: ['Read'] },
    { primaryPermissionNames: ['Read'] },
    { visibility: { ...visibility, requiredPermissionName: 'Audit' } },
    { visibility: { ...visibility, anyPermissionNames: ['Edit'] } },
    { visibility: { ...visibility, hasOtherConditions: true } },
  ])('撤销草稿关联范围变化需重新核对 %j', (fields) => {
    expect(affectedMenus([{ ...page, ...fields }], pending)).not.toBe(original);
  });

  it('相同页面移到不同目录会改变批量授权范围', () => {
    const under = (parent: string) =>
      affectedMenus([menu(parent, { children: [page] })], pending);
    expect(under('sales')).not.toBe(under('reports'));
  });

  it('显示条件可以引用未绑定的按钮', () => {
    const onlyCondition = menu('summary', { visibility });
    const empty = affectedMenus(undefined, pending);
    expect(affectedMenus([onlyCondition], pending)).not.toBe(empty);
    expect(affectedMenus([onlyCondition], new Map([['Read', true]]))).not.toBe(
      empty,
    );
    expect(affectedMenus([onlyCondition], new Map([['Other', true]]))).toBe(
      empty,
    );
  });

  it('重新排序和修改无关权限不使草稿过期，也不改写服务端顺序', () => {
    const other = menu('other', { permissionNames: ['Edit'] });
    const reordered = {
      ...page,
      permissionNames: ['Edit', 'Audit'],
      primaryPermissionNames: ['Edit'],
      visibility: { ...visibility, anyPermissionNames: ['Audit', 'Edit'] },
    };
    expect(affectedMenus([other, reordered], pending)).toEqual(
      affectedMenus([page, other], pending),
    );
    expect(visibility.anyPermissionNames).toEqual(['Edit', 'Audit']);
    expect(reordered.visibility.anyPermissionNames).toEqual(['Audit', 'Edit']);
  });
});

describe('权限编辑位置', () => {
  it('服务端未返回菜单时保留原生分组和父子权限，忽略空组', () => {
    const result = index(undefined, [
      ...groups,
      { name: 'Other', displayName: '其他', permissions: [] },
    ]);
    expect([...result.groupsByName.keys()]).toEqual(['Orders']);
    expect(result.byName.get('Edit')?.path).toBe('订单 › 查看');
    expect(result.shared.get('Edit')).toEqual([{ id: 'Orders', path: '订单' }]);
  });

  it('旧版父权限只有一个菜单时，未挂载的子项跟随父级', () => {
    const result = index([menu('one', { permissionNames: ['Read'] })]);
    expect(result.shared.get('Edit')).toEqual([{ id: 'one', path: 'one' }]);
  });

  it('父权限属于多个页面时子项仍可检索且不自动归属', () => {
    const pages = ['z', 'a'].map((id) =>
      menu(id, { permissionNames: ['Read'] }),
    );
    const result = index(pages);
    expect(result.shared.get('Read')?.map(({ id }) => id)).toEqual(['a', 'z']);
    expect(result.shared.has('Edit')).toBe(false);
    expect(result.byName.get('Edit')?.searchText).toContain('修改');
  });

  it('显式主页面优先于按菜单 ID 选择的旧版归属', () => {
    const result = index([
      menu('a', { permissionNames: ['Read'], primaryPermissionNames: [] }),
      menu('z', {
        permissionNames: ['Read'],
        primaryPermissionNames: ['Read'],
      }),
    ]);
    expect(result.shared.get('Read')?.map(({ id }) => id)).toEqual(['z', 'a']);
    expect(result.shared.has('Edit')).toBe(false);
  });

  it('危险路径的子菜单不能夺取有效页面的权限', () => {
    const result = index([
      menu('external', {
        path: '//outside.example/path',
        children: [menu('a', { permissionNames: ['Read'] })],
      }),
      menu('local', { path: '/orders', permissionNames: ['Read'] }),
    ]);
    expect(result.shared.get('Read')).toEqual([{ id: 'local', path: 'local' }]);
  });

  it('循环父关系不能导致重复授权或漏掉孤立权限', () => {
    const source = [
      {
        ...groups[0],
        permissions: [
          {
            name: 'Left',
            displayName: '左',
            parentName: 'Right',
            isGranted: true,
          },
          {
            name: 'Right',
            displayName: '右',
            parentName: 'Left',
            isGranted: false,
          },
          {
            name: 'Other',
            displayName: '另一个',
            parentName: 'Gone',
            isGranted: false,
          },
        ],
      },
    ];
    const result = index([], source);
    const names = result.groupsByName
      .get('Orders')
      ?.rows.map(({ permission }) => permission.name);
    expect(names?.sort()).toEqual(['Left', 'Other', 'Right']);
    expect(index([menu('empty')], source).allRows).toHaveLength(3);
  });
});
