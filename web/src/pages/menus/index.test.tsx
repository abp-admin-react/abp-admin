import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App } from 'antd';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import {
  getMenuTree,
  getPermissionOptions,
  MENU_TYPE,
  type MenuTreeDto,
  updateMenu,
  updateMenuButtons,
} from '@/abp/menus';
import MenuManagement from './index';

const { access, push, model } = vi.hoisted(() => ({
  model: {
    initialState: {
      currentUser: { userid: 'alice' },
      currentTenant: { id: 't1' },
      sessionGeneration: 1,
      rolePermissionRevision: 0,
    },
    setInitialState: vi.fn(),
  },
  access: {
    canManageMenus: true,
    canCreateMenus: true,
    canUpdateMenus: true,
    canDeleteMenus: true,
    canManageRoles: true,
    canManageRolePermissions: true,
  },
  push: vi.fn(),
}));
vi.mock('@umijs/max', () => ({
  useAccess: () => access,
  useModel: () => model,
  history: { push },
}));
vi.mock('@/abp/menus', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/abp/menus')>()),
  getMenuTree: vi.fn(),
  getPermissionOptions: vi.fn().mockResolvedValue({ items: [] }),
  deleteMenu: vi.fn(),
  updateMenuButtons: vi.fn(),
  updateMenu: vi.fn(),
}));
vi.mock('./components/MenuFormModal', () => ({
  default: ({
    target,
    onSaved,
    onChooseButton,
  }: {
    target?: object;
    onChooseButton?: () => void;
    onSaved: (action: string) => void;
  }) =>
    target ? (
      <>
        {onChooseButton && (
          <button type="button" onClick={onChooseButton}>
            选择按钮类型
          </button>
        )}
        <button type="button" onClick={() => onSaved('创建')}>
          完成菜单保存
        </button>
      </>
    ) : null,
}));
vi.mock('@ant-design/pro-components', () => ({
  PageContainer: ({ children }: React.PropsWithChildren) => children,
}));

function node(
  id: string,
  title: string,
  orderNo: number,
  children: MenuTreeDto[] = [],
): MenuTreeDto {
  return {
    id,
    title,
    orderNo,
    type: children.length ? MENU_TYPE.Catalog : MENU_TYPE.Menu,
    isEnabled: true,
    isHide: false,
    children,
  };
}
const leaf = {
  ...node('leaf', '订单管理', 20),
  anyPermissionNames: ['Orders.Read', 'Orders.Write'],
};
const sibling = node('sibling', '收款列表', 10);
const section = node('section', '交易配置', 1, [leaf, sibling]);
const root = node('root', '业务中心', 2, [section]);
const other = node('other', '工作台', 1);

function row(title: string) {
  const element = screen.getByText(title).closest('tr');
  if (!element) throw Error(`找不到菜单行 ${title}`);
  return within(element);
}
function search(q: string) {
  const input = screen.getByRole('searchbox', { name: '搜索菜单' });
  fireEvent.change(input, { target: { value: q } });
  fireEvent.keyDown(input, { key: 'Enter', code: 'Enter', keyCode: 13 });
  fireEvent.keyUp(input, { key: 'Enter', code: 'Enter', keyCode: 13 });
}

describe('菜单原生树表', () => {
  beforeEach(() => {
    access.canManageMenus = true;
    access.canCreateMenus = true;
    access.canUpdateMenus = true;
    vi.mocked(updateMenuButtons).mockClear();
    access.canManageRolePermissions = true;
    access.canManageRoles = true;
    model.initialState.sessionGeneration = 1;
    model.initialState.rolePermissionRevision = 0;
    model.setInitialState.mockClear();
    push.mockClear();
    vi.mocked(getMenuTree).mockReset();
    vi.mocked(updateMenu).mockClear();
    vi.mocked(getMenuTree).mockResolvedValue({ items: [root, other] });
  });

  it('同时展示必需和任一条件，可按名称或代码找到菜单再去选择角色', async () => {
    const menu = { ...leaf, id: 'order/a', permissionName: 'Trade.Entry' };
    vi.mocked(getMenuTree).mockResolvedValueOnce({ items: [menu, other] });
    vi.mocked(getPermissionOptions).mockResolvedValueOnce({
      items: [
        { name: 'Trade.Entry', displayName: '交易入口' },
        { name: 'Orders.Read', displayName: '查看订单' },
        { name: 'Orders.Write', displayName: '修改订单' },
      ],
    });
    render(
      <App>
        <MenuManagement />
      </App>,
    );
    fireEvent.click(
      await screen.findByRole('button', { name: '查看订单管理的显示条件' }),
    );
    await screen.findByText('交易入口');

    expect(screen.getByText('还需任一')).toBeInTheDocument();
    expect(screen.getByText('查看订单')).toBeInTheDocument();
    expect(screen.getByText('修改订单')).toBeInTheDocument();
    for (const term of ['Trade.Entry', '交易入口', 'Orders.Read', '修改订单']) {
      search(term);
      expect(screen.getByText('订单管理')).toBeVisible();
      expect(screen.queryByText('工作台')).toBeNull();
    }
    fireEvent.click(row('订单管理').getByText('角色授权'));
    expect(push).toHaveBeenCalledWith(
      '/administration/identity/roles?menuId=order%2Fa',
      { menuTitle: menu.title, menuPath: menu.path },
    );
  });

  it.each(['canManageRoles', 'canManageRolePermissions'] as const)(
    '没有 %s 时不显示角色授权',
    async (key) => {
      access[key] = false;
      render(
        <App>
          <MenuManagement />
        </App>,
      );
      await screen.findByText('业务中心');
      fireEvent.click(screen.getByText('展开全部'));
      await screen.findByText('订单管理');
      expect(screen.queryByText('角色授权')).toBeNull();
    },
  );

  it('停用目录阻止整个分支定向授权，隐藏目录仍允许对子菜单授权', async () => {
    vi.mocked(getMenuTree).mockResolvedValueOnce({
      items: [
        { ...section, isEnabled: false },
        { ...node('hidden', '隐藏目录', 3, [other]), isHide: true },
      ],
    });
    render(
      <App>
        <MenuManagement />
      </App>,
    );
    await screen.findByText('交易配置');
    fireEvent.click(screen.getByText('展开全部'));
    expect(row('订单管理').getByText('上级停用')).toBeVisible();
    expect(row('订单管理').queryByText('角色授权')).toBeNull();
    expect(row('工作台').getByText('角色授权')).toBeVisible();
  });

  it('按路由功能展示只读行，入口条件不充当页面操作，授权仅定位到可见页面', async () => {
    const report = {
      ...node('reports', '报表查询', 1),
      path: '/reports/preview',
      anyPermissionNames: ['Reports.Read', 'Reports.Configuration'],
      pagePermissionNames: ['Reports.Read'],
    };
    vi.mocked(getMenuTree).mockResolvedValueOnce({
      items: [
        { ...node('biz', '业务中心', 1, [report]), pagePermissionNames: [] },
        { ...leaf, pagePermissionNames: [] },
        {
          ...sibling,
          pagePermissionNames: ['Reports.Configuration'],
          isHide: true,
        },
      ],
    });
    vi.mocked(getPermissionOptions).mockResolvedValueOnce({
      items: [
        { name: 'Reports.Read', displayName: '报表查询（只读）' },
        { name: 'Reports.Configuration', displayName: '报表配置' },
      ],
    });
    render(
      <App>
        <MenuManagement />
      </App>,
    );
    await screen.findByText('业务中心');
    fireEvent.click(row('业务中心').getByRole('button', { expanded: false }));
    expect(row('报表查询').getByText('菜单')).toBeVisible();
    expect(screen.queryByText('Reports.Read')).toBeNull();
    expect(screen.getAllByText('角色授权')).toHaveLength(1);
    fireEvent.click(row('报表查询').getByRole('button', { expanded: false }));
    const fn = row('Reports.Read');
    expect(fn.getByText('报表查询（只读）')).toBeVisible();
    expect(fn.queryByText('编辑')).toBeNull();
    expect(fn.queryByText('删除')).toBeNull();
    fireEvent.click(fn.getByText('角色授权'));
    expect(push).toHaveBeenCalledWith(
      '/administration/identity/roles?menuId=reports',
      {
        menuTitle: '报表查询',
        menuPath: report.path,
        permissionName: 'Reports.Read',
        permissionTitle: '报表查询（只读）',
      },
    );
    expect(fn.queryByText(/授权或撤销/)).toBeNull();
    expect(screen.queryByText('Reports.Configuration')).toBeNull();
    fireEvent.click(row('报表查询').getByText('角色授权'));
    expect(push).toHaveBeenCalledWith(
      '/administration/identity/roles?menuId=reports',
      { menuTitle: '报表查询', menuPath: report.path },
    );
  });

  it('按操作译名和代码搜索保留祖先，共用范围包含被筛选掉的入口', async () => {
    const name = 'Orders.Edit';
    const entry = { ...leaf, path: '/orders', pagePermissionNames: [name] };
    vi.mocked(getMenuTree).mockResolvedValueOnce({
      items: [
        node('section', '交易配置', 1, [
          entry,
          { ...sibling, path: '/refunds', pagePermissionNames: [name] },
        ]),
        other,
      ],
    });
    vi.mocked(getPermissionOptions).mockResolvedValueOnce({
      items: [{ name, displayName: '修改订单' }],
    });
    render(
      <App>
        <MenuManagement />
      </App>,
    );
    await screen.findByText('交易配置');
    search(name);
    expect(await screen.findAllByText('修改订单')).toHaveLength(2);
    expect(screen.getByText('交易配置')).toBeVisible();
    expect(screen.queryByText('工作台')).toBeNull();
    search('修改订单');
    expect(screen.getAllByLabelText('查看共用该权限的2个页面')).toHaveLength(2);
    search('/orders');
    expect(screen.queryByText('收款列表')).toBeNull();
    fireEvent.click(screen.getByLabelText('查看共用该权限的2个页面'));
    expect(await screen.findByText('交易配置 › 收款列表')).toBeInTheDocument();
  });

  it('点击刷新重新读取菜单并显示更改', async () => {
    vi.mocked(getMenuTree)
      .mockResolvedValueOnce({ items: [other] })
      .mockResolvedValueOnce({ items: [root, other] });
    render(
      <App>
        <MenuManagement />
      </App>,
    );
    await screen.findByText('工作台');
    fireEvent.click(screen.getByRole('button', { name: '刷新菜单树' }));
    expect(await screen.findByText('业务中心')).toBeVisible();
    expect(getMenuTree).toHaveBeenCalledTimes(2);
  });
  it('保存引发的新读取不会被迟到的旧菜单覆盖', async () => {
    const stale = Promise.withResolvers<{ items: MenuTreeDto[] }>();
    vi.mocked(getMenuTree)
      .mockReturnValueOnce(stale.promise)
      .mockResolvedValueOnce({ items: [root, other] });
    render(
      <App>
        <MenuManagement />
      </App>,
    );
    fireEvent.click(screen.getByRole('button', { name: '新增' }));
    fireEvent.click(screen.getByRole('button', { name: '完成菜单保存' }));
    expect(await screen.findByText('业务中心')).toBeVisible();
    expect(vi.mocked(getMenuTree).mock.calls[0][0]?.aborted).toBe(true);
    expect(model.setInitialState).toHaveBeenCalledOnce();
    const refresh = model.setInitialState.mock.calls[0][0];
    expect(refresh(model.initialState)).toEqual({
      ...model.initialState,
      menuRevision: 1,
      rolePermissionRevision: 0,
    });
    for (const next of [
      { sessionGeneration: 2 },
      { currentTenant: { id: 'other' } },
      { currentUser: { userid: 'bob' } },
      { rolePermissionRevision: 3 },
    ]) {
      const session = { ...model.initialState, ...next };
      expect(refresh(session)).toBe(session);
    }
    await act(async () => stale.resolve({ items: [other] }));
    expect(screen.getByText('业务中心')).toBeVisible();
  });
  it.each(['canCreateMenus', 'canUpdateMenus'] as const)(
    '只收回 %s 时关闭对应的菜单表单，保留其他操作和列表',
    async (permission) => {
      const page = () => (
        <App>
          <MenuManagement />
        </App>
      );
      const view = render(page());
      await screen.findByText('工作台');
      const create = () => screen.queryByText('新增');
      const edit = () => row('工作台').queryByText('编辑');
      const [revoked, retained] =
        permission === 'canCreateMenus' ? [create, edit] : [edit, create];
      const trigger = revoked();
      if (!trigger) throw Error(`未显示 ${permission} 对应的操作`);
      fireEvent.click(trigger);
      expect(screen.getByText('完成菜单保存')).toBeVisible();
      access[permission] = false;
      view.rerender(page());
      expect(screen.queryByText('完成菜单保存')).toBeNull();
      expect(revoked()).toBeNull();
      expect(retained()).toBeVisible();
      access[permission] = true;
      view.rerender(page());
      expect(screen.queryByText('完成菜单保存')).toBeNull();
      expect(getMenuTree).toHaveBeenCalledTimes(1);
    },
  );

  it('撤权时关闭原编辑器并移除菜单树，旧请求不能恢复内容', async () => {
    const stale = Promise.withResolvers<{ items: MenuTreeDto[] }>();
    vi.mocked(getMenuTree)
      .mockResolvedValueOnce({ items: [other] })
      .mockReturnValueOnce(stale.promise);
    const renderTree = () => (
      <App>
        <MenuManagement />
      </App>
    );
    const view = render(renderTree());
    await screen.findByText('工作台');
    fireEvent.click(row('工作台').getByText('编辑'));
    expect(screen.getByText('完成菜单保存')).toBeVisible();
    model.initialState.rolePermissionRevision++;
    view.rerender(renderTree());
    expect(screen.queryByText('工作台')).toBeNull();
    expect(screen.queryByText('完成菜单保存')).toBeNull();
    access.canManageMenus = false;
    view.rerender(renderTree());
    expect(vi.mocked(getMenuTree).mock.calls[1][0]?.aborted).toBe(true);
    await act(async () => stale.resolve({ items: [root] }));
    expect(screen.queryByText('订单管理')).toBeNull();
    expect(model.setInitialState).not.toHaveBeenCalled();
  });
  it('搜索折叠的孙菜单时保留两级祖先，清空后恢复展开状态，筛选后的父级仍不可删除', async () => {
    render(
      <App>
        <MenuManagement />
      </App>,
    );
    await screen.findByText('业务中心');
    fireEvent.click(screen.getByText('展开全部'));
    await screen.findByText('订单管理');
    fireEvent.click(row('业务中心').getByRole('button', { expanded: true }));
    expect(screen.queryByText('订单管理')).toBeNull();
    search('orders.write');
    expect(await screen.findByText('订单管理')).toBeVisible();
    expect(
      row('交易配置').getByRole('button', { expanded: true }),
    ).toBeVisible();
    expect(
      row('业务中心').getByRole('button', { expanded: true }),
    ).toBeVisible();
    expect(screen.queryByText('收款列表')).toBeNull();
    expect(screen.queryByText('工作台')).toBeNull();
    search('业务中心');
    expect(row('业务中心').queryByRole('button', { name: '删除' })).toBeNull();
    expect(
      row('业务中心').queryByRole('button', { expanded: true }),
    ).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: '清除筛选' }));
    expect(
      row('业务中心').getByRole('button', { expanded: false }),
    ).toBeVisible();
    expect(screen.queryByText('订单管理')).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: '展开全部' }));
    expect(await screen.findByText('订单管理')).toBeVisible();
  });

  it('排序独立应用于同级节点，列条件与关键词必须在同一节点同时成立', async () => {
    render(
      <App>
        <MenuManagement />
      </App>,
    );
    await screen.findByText('业务中心');
    fireEvent.click(screen.getByText('展开全部'));
    fireEvent.click(screen.getByRole('columnheader', { name: /排序/ }));
    const titles = screen
      .getAllByRole('row')
      .map((r) => r.querySelector('td')?.textContent);
    expect(titles.filter(Boolean)).toEqual([
      '工作台',
      '业务中心',
      '交易配置',
      '收款列表',
      '订单管理',
    ]);
    fireEvent.click(
      within(
        screen.getByRole('columnheader', { name: /权限标识/ }),
      ).getByLabelText('筛选权限标识'),
    );
    const field = await screen.findByRole('textbox', {
      name: '查询权限标识',
    });
    fireEvent.change(field, { target: { value: 'orders.read' } });
    fireEvent.keyDown(field, { key: 'Enter', code: 'Enter', keyCode: 13 });
    expect(screen.queryByText('收款列表')).toBeNull();
    expect(await screen.findByText('订单管理')).toBeVisible();
    search('业务中心');
    expect(screen.queryByText('业务中心')).toBeNull();
    expect(screen.queryByText('订单管理')).toBeNull();
  });
  it('使用原生类型筛选器在完整树中查询，并抑制输入法确认时的提前搜索', async () => {
    render(
      <App>
        <MenuManagement />
      </App>,
    );
    await screen.findByText('业务中心');
    fireEvent.mouseDown(screen.getByRole('combobox', { name: '筛选类型' }));
    const option = (await screen.findAllByText('目录')).find((e) =>
      e.closest('.ant-select-item'),
    );
    if (!option) throw Error('目录筛选项不存在');
    fireEvent.click(option);
    expect(screen.queryByText('订单管理')).toBeNull();
    expect(row('交易配置').getByText('目录')).toBeVisible();
    fireEvent.click(screen.getByRole('button', { name: '清除筛选' }));
    fireEvent.click(screen.getByText('展开全部'));
    const field = screen.getByRole('searchbox', { name: '搜索菜单' });
    fireEvent.change(field, { target: { value: 'nothing-matches' } });
    fireEvent.keyDown(field, { key: 'Enter', code: 'Enter', keyCode: 229 });
    expect(screen.getByText('订单管理')).toBeVisible();
  });

  const editable = {
    ...sibling,
    path: '/pay',
    concurrencyStamp: 'initial',
    availableButtonNames: ['Orders.Read', 'Orders.Edit'],
    pagePermissionNames: ['Orders.Read', 'Orders.Edit'],
  };
  function configure(menu = editable) {
    vi.mocked(getMenuTree).mockResolvedValue({ items: [menu] });
    vi.mocked(getPermissionOptions).mockResolvedValueOnce({
      items: [
        { name: 'Orders.Read', displayName: '查看订单' },
        { name: 'Orders.Edit', displayName: '修改订单' },
      ],
    });
    render(
      <App>
        <MenuManagement />
      </App>,
    );
  }
  it('按钮排序只回传当前页面的有序键与并发戳，不修改侧栏或角色', async () => {
    configure();
    fireEvent.click(await screen.findByText('配置按钮'));
    fireEvent.click(
      await screen.findByRole('button', { name: '上移修改订单' }),
    );
    const dialog = within(screen.getByRole('dialog'));
    expect(
      dialog.getAllByRole('checkbox').map((e) => e.getAttribute('name')),
    ).toEqual(['Orders.Edit', 'Orders.Read']);
    fireEvent.click(dialog.getByText('保存按钮'));
    await waitFor(() =>
      expect(updateMenuButtons).toHaveBeenCalledExactlyOnceWith(
        'sibling',
        {
          permissionNames: ['Orders.Edit', 'Orders.Read'],
          concurrencyStamp: 'initial',
        },
        { expectedUserId: 'alice', expectedTenantId: 't1' },
      ),
    );
    expect(updateMenu).not.toHaveBeenCalled();
    expect(model.setInitialState).not.toHaveBeenCalled();
    expect(push).not.toHaveBeenCalled();
    expect(getMenuTree).toHaveBeenCalledTimes(2);
  });
  it('移除最后一个按钮显式提交空列表，恢复默认提交 null', async () => {
    configure({ ...editable, pagePermissionNames: ['Orders.Read'] });
    fireEvent.click(await screen.findByText('配置按钮'));
    fireEvent.click(await screen.findByRole('checkbox', { name: /查看订单/ }));
    fireEvent.click(screen.getByText('保存按钮'));
    await waitFor(() =>
      expect(updateMenuButtons).toHaveBeenCalledWith(
        'sibling',
        {
          permissionNames: [],
          concurrencyStamp: 'initial',
        },
        { expectedUserId: 'alice', expectedTenantId: 't1' },
      ),
    );
    fireEvent.click(row('收款列表').getByText('配置按钮'));
    fireEvent.click(await screen.findByText('恢复默认'));
    fireEvent.click(screen.getByText('保存按钮'));
    await waitFor(() =>
      expect(updateMenuButtons).toHaveBeenLastCalledWith(
        'sibling',
        {
          permissionNames: null,
          concurrencyStamp: 'initial',
        },
        { expectedUserId: 'alice', expectedTenantId: 't1' },
      ),
    );
  });
  it('没有菜单更新权不能改按钮或状态，仍可按独立的角色授权权限定位', async () => {
    access.canUpdateMenus = false;
    configure();
    await screen.findByText('收款列表');
    expect(screen.queryByText('配置按钮')).toBeNull();
    expect(screen.queryByRole('switch')).toBeNull();
    expect(row('收款列表').getByText('角色授权')).toBeVisible();
  });
  it('快捷开关只改变导航状态，不回写按钮集合和模板附加条件', async () => {
    configure();
    fireEvent.click(await screen.findByRole('switch'));
    fireEvent.click(await screen.findByText('OK'));
    await waitFor(() =>
      expect(updateMenu).toHaveBeenCalledExactlyOnceWith(
        'sibling',
        expect.objectContaining({
          isEnabled: false,
          concurrencyStamp: 'initial',
        }),
        { expectedUserId: 'alice', expectedTenantId: 't1' },
      ),
    );
    const payload = vi.mocked(updateMenu).mock.calls[0][1];
    for (const key of [
      'pagePermissionNames',
      'availableButtonNames',
      'anyPermissionNames',
      'children',
    ])
      expect(payload).not.toHaveProperty(key);
    expect(updateMenuButtons).not.toHaveBeenCalled();
  });

  it('从新增按钮入口保存时完整展开所属菜单路径，保持原有导航状态', async () => {
    vi.mocked(getMenuTree).mockResolvedValue({
      items: [node('top', '上级目录', 1, [editable])],
    });
    vi.mocked(getPermissionOptions).mockResolvedValueOnce({ items: [] });
    render(
      <App>
        <MenuManagement />
      </App>,
    );
    await screen.findByText('上级目录');
    fireEvent.click(screen.getByRole('button', { name: '新增' }));
    fireEvent.click(screen.getByRole('button', { name: '选择按钮类型' }));
    fireEvent.mouseDown(screen.getByRole('combobox', { name: '所属菜单' }));
    fireEvent.click(await screen.findByText('上级目录 › 收款列表'));
    fireEvent.click(
      await screen.findByRole('button', { name: '上移Orders.Edit' }),
    );
    fireEvent.click(screen.getByText('保存按钮'));
    await waitFor(() => expect(updateMenuButtons).toHaveBeenCalledTimes(1));
    expect(
      row('上级目录').getByRole('button', { expanded: true }),
    ).toBeVisible();
    expect(
      row('收款列表').getByRole('button', { expanded: true }),
    ).toBeVisible();
  });
});
