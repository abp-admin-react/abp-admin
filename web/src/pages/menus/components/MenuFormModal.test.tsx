import {
  fireEvent,
  render,
  screen,
  waitFor,
  within,
} from '@testing-library/react';
import { App, ConfigProvider } from 'antd';
import zhCN from 'antd/locale/zh_CN';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import {
  createMenu,
  MENU_TYPE,
  type MenuTreeDto,
  updateMenu,
} from '@/abp/menus';
import MenuFormModal from './MenuFormModal';
import { permissionLabels, queryMenuTree } from './menuTree';
import {
  buildPermissionTreeData,
  type MenuEditTarget,
  toMenuTreeSelectData,
} from './menuTypes';

vi.mock('@umijs/max', () => ({ request: vi.fn() }));
vi.mock('@/abp/menus', async (original) => ({
  ...(await original<typeof import('@/abp/menus')>()),
  updateMenu: vi.fn(),
  createMenu: vi.fn(),
}));

const node: MenuTreeDto = {
  id: 'orders',
  title: '交易',
  path: '/business',
  orderNo: 101,
  name: 'trade',
  remark: '演示',
  icon: 'wallet',
  type: MENU_TYPE.Catalog,
  isHide: false,
  isEnabled: true,
  permissionName: 'Trade',
  anyPermissionNames: ['Orders.Read', 'Orders.Write'],
  concurrencyStamp: 'stamp',
  children: [],
};
const options = [
  { name: 'Trade', displayName: '交易管理' },
  { name: 'Orders.Read', displayName: '查看订单' },
  { name: 'Orders.Write', displayName: '修改订单' },
];

function openEditor(current = node) {
  return openTarget({ mode: 'edit', node: current });
}

async function expandOptions() {
  fireEvent.click(await screen.findByText('更多设置'));
  return within(await screen.findByRole('region', { name: '侧栏显示预览' }));
}

function openTarget(target: MenuEditTarget, onChooseButton?: () => void) {
  const onSaved = vi.fn();
  const tree = [
    { ...node, title: '停用的分组', id: 'blocked', isEnabled: false },
  ];
  const { disabledBranches } = queryMenuTree(tree, '其他名称', {});
  render(
    <ConfigProvider locale={zhCN} theme={{ token: { motion: false } }}>
      <App>
        <MenuFormModal
          context={{ expectedUserId: 'alice', expectedTenantId: 't1' }}
          target={target}
          onChooseButton={onChooseButton}
          menuTreeData={[]}
          permissionTreeData={buildPermissionTreeData(options)}
          labels={permissionLabels(options)}
          disabledBranches={disabledBranches}
          onClose={vi.fn()}
          onSaved={onSaved}
        />
      </App>
    </ConfigProvider>,
  );
  return onSaved;
}

describe('菜单显示条件编辑', () => {
  beforeEach(() => {
    vi.mocked(updateMenu).mockReset().mockResolvedValue(node);
    vi.mocked(createMenu).mockReset().mockResolvedValue(node);
  });

  it('新建预选目录，切换菜单才选择路由，切换按钮交给按钮配置，不发送导航写请求', async () => {
    const chooseButton = vi.fn();
    openTarget({ mode: 'create', type: MENU_TYPE.Catalog }, chooseButton);
    expect(await screen.findByRole('radio', { name: '目录' })).toBeChecked();
    expect(screen.queryByLabelText('路由地址')).toBeNull();
    expect(screen.queryByRole('switch', { name: '隐藏此项' })).toBeNull();
    fireEvent.click(screen.getByRole('radio', { name: '菜单' }));
    expect(await screen.findByLabelText('路由地址')).toBeVisible();
    fireEvent.click(screen.getByRole('radio', { name: '按钮' }));
    expect(chooseButton).toHaveBeenCalledOnce();
    expect(createMenu).not.toHaveBeenCalled();
    expect(updateMenu).not.toHaveBeenCalled();
  });

  it('未提供按钮编辑时仅可新增目录和菜单，菜单必须选路由', async () => {
    openTarget({ mode: 'create' });
    expect(await screen.findByRole('radio', { name: '菜单' })).toBeChecked();
    expect(screen.queryByRole('radio', { name: '按钮' })).toBeNull();
    fireEvent.change(screen.getByLabelText('菜单名称'), {
      target: { value: '业务中心' },
    });
    fireEvent.click(screen.getByRole('button', { name: '保存菜单' }));
    expect(await screen.findByText('请选择路由地址')).toBeVisible();
    expect(createMenu).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole('radio', { name: '目录' }));
    fireEvent.click(screen.getByRole('button', { name: '保存菜单' }));
    await waitFor(() =>
      expect(createMenu).toHaveBeenCalledWith(
        expect.objectContaining({
          title: '业务中心',
          type: MENU_TYPE.Catalog,
          path: null,
        }),
        { expectedUserId: 'alice', expectedTenantId: 't1' },
      ),
    );
  });

  it('旧目录路径不自动成为新页面路由', async () => {
    openEditor();
    fireEvent.click(await screen.findByRole('radio', { name: '菜单' }));
    expect(await screen.findByLabelText('路由地址')).toBeVisible();
    fireEvent.click(screen.getByRole('button', { name: '保存菜单' }));
    expect(await screen.findByText('请选择路由地址')).toBeVisible();
    expect(updateMenu).not.toHaveBeenCalled();
  });

  it('页面改为目录时提示按钮重置，不把路由和按钮带到目录，保留原侧栏条件与并发戳', async () => {
    const onSaved = openEditor({
      ...node,
      type: MENU_TYPE.Menu,
      path: '/collection/orders',
      pagePermissionNames: ['Orders.Edit'],
      availableButtonNames: ['Orders.Edit', 'Orders.List'],
    });
    fireEvent.click(await screen.findByRole('radio', { name: '目录' }));
    expect(await screen.findByText(/将重置按钮配置/)).toBeVisible();
    expect(screen.queryByLabelText('路由地址')).toBeNull();
    fireEvent.click(screen.getByRole('button', { name: '保存菜单' }));
    await waitFor(() => expect(onSaved).toHaveBeenCalledOnce());
    const dto = vi.mocked(updateMenu).mock.calls[0][1];
    expect(dto).toMatchObject({
      type: MENU_TYPE.Catalog,
      path: null,
      permissionName: 'Trade',
      concurrencyStamp: 'stamp',
    });
    expect(dto).not.toHaveProperty('pagePermissionNames');
    expect(dto).not.toHaveProperty('availableButtonNames');
  });

  it('带子级目录不能改为页面，编辑不显示按钮选项', async () => {
    openTarget(
      { mode: 'edit', node: { ...node, children: [{ ...node, id: 'child' }] } },
      vi.fn(),
    );
    expect(await screen.findByRole('radio', { name: '菜单' })).toBeDisabled();
    expect(screen.queryByRole('radio', { name: '按钮' })).toBeNull();
  });

  it('只允许挂到目录，旧页面下的子项仅编辑该子项时可以保留原上级，排除自身及后代', () => {
    const page = {
      ...node,
      id: 'page',
      type: MENU_TYPE.Menu,
      children: [
        { ...node, id: 'child', children: [{ ...node, id: 'grandchild' }] },
      ],
    };
    const tree = [
      {
        ...node,
        id: 'root',
        children: [page, { ...node, id: 'sibling', type: MENU_TYPE.Menu }],
      },
    ];
    const creating = toMenuTreeSelectData(tree);
    expect(creating[0].children).toHaveLength(1);
    expect(creating[0].children[0]).toMatchObject({
      value: 'page',
      disabled: true,
    });
    expect(creating[0].children[0].children[0]).toMatchObject({
      value: 'child',
      disabled: false,
    });
    expect(toMenuTreeSelectData(tree, 'child')[0].children).toEqual([
      expect.objectContaining({ value: 'page', disabled: false, children: [] }),
    ]);
    expect(toMenuTreeSelectData(tree, 'root')).toEqual([]);
  });

  it('复制布局时默认停用，不继承原菜单路由、显示条件、功能和并发戳', async () => {
    const onSaved = vi.fn();
    render(
      <ConfigProvider locale={zhCN} theme={{ token: { motion: false } }}>
        <App>
          <MenuFormModal
            context={{ expectedUserId: 'alice', expectedTenantId: 't1' }}
            target={{
              mode: 'create',
              copyOf: { ...node, pagePermissionNames: ['Trade.Edit'] },
            }}
            menuTreeData={[]}
            permissionTreeData={buildPermissionTreeData(options)}
            labels={permissionLabels(options)}
            disabledBranches={new Map()}
            onClose={vi.fn()}
            onSaved={onSaved}
          />
        </App>
      </ConfigProvider>,
    );
    await waitFor(() =>
      expect(screen.getByText(/新菜单默认停用/)).toBeVisible(),
    );
    fireEvent.change(screen.getByLabelText('菜单名称'), {
      target: { value: '副本' },
    });
    fireEvent.click(screen.getByRole('button', { name: '保存菜单' }));
    await waitFor(() => expect(onSaved).toHaveBeenCalledOnce());
    const value = vi.mocked(createMenu).mock.calls[0][0];
    expect(value).toMatchObject({
      title: '副本',
      isEnabled: false,
      path: null,
      permissionName: null,
      icon: node.icon,
      orderNo: node.orderNo,
    });
    expect(value).not.toHaveProperty('pagePermissionNames');
    expect(value).not.toHaveProperty('anyPermissionNames');
    expect(value).not.toHaveProperty('concurrencyStamp');
    expect(updateMenu).not.toHaveBeenCalled();
  });

  it('菜单编辑可核对页面功能，保存时不提交功能定义', async () => {
    const onSaved = openEditor({
      ...node,
      type: MENU_TYPE.Menu,
      path: '/collection/orders',
      pagePermissionNames: ['Orders.Edit'],
    });
    const preview = await expandOptions();
    fireEvent.click(await preview.findByText('查看 1 项'));
    expect(preview.getByText('Orders.Edit')).toBeVisible();
    fireEvent.click(screen.getByRole('button', { name: '保存菜单' }));
    await waitFor(() => expect(onSaved).toHaveBeenCalledOnce());
    expect(vi.mocked(updateMenu).mock.calls[0][1]).not.toHaveProperty(
      'pagePermissionNames',
    );
  });

  it('预览保留筛选范围外上级的停用原因', async () => {
    openEditor({ ...node, parentId: 'blocked' });
    await waitFor(() =>
      expect(screen.getByText(/上级「停用的分组」停用/)).toBeVisible(),
    );
  });

  it('权限译名冲突时用父级区分，仍有重名时回退代码', () => {
    const labels = permissionLabels([
      ...options,
      { name: 'Orders', displayName: '订单管理' },
      { name: 'Trade.Read', displayName: '查看', parentName: 'Trade' },
      { name: 'Orders.List', displayName: '查看', parentName: 'Orders' },
      { name: 'Orders.All', displayName: '查看', parentName: 'Orders' },
    ]);
    expect(labels.get('Trade.Read')).toBe('交易管理 · 查看');
    expect(labels.get('Orders.List')).toBe('订单管理 · 查看（Orders.List）');
    expect(labels.get('Orders.All')).toBe('订单管理 · 查看（Orders.All）');
  });

  it('预览实时反映隐藏和停用，不改角色，保留目录路径、并发戳与折叠项，不提交只读模板条件', async () => {
    const onSaved = openEditor();
    const preview = await expandOptions();
    await waitFor(() => expect(preview.getByText('交易管理')).toBeVisible());
    expect(preview.getByText('还需任一')).toBeVisible();
    expect(preview.getByText('必须具备')).toBeVisible();
    expect(preview.getByText('查看订单')).toBeVisible();
    const [enabled, hidden] = screen.getAllByRole('switch');
    fireEvent.click(hidden);
    expect(await screen.findByText(/子菜单可上移显示/)).toBeVisible();
    fireEvent.click(enabled);
    expect(await screen.findByText(/此项和所有子菜单都不会显示/)).toBeVisible();
    expect(updateMenu).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole('button', { name: '保存菜单' }));
    await waitFor(() => expect(onSaved).toHaveBeenCalledOnce());
    expect(updateMenu).toHaveBeenCalledWith(
      node.id,
      expect.objectContaining({
        name: node.name,
        path: node.path,
        icon: node.icon,
        orderNo: node.orderNo,
        remark: node.remark,
        isEnabled: false,
        isHide: true,
        concurrencyStamp: node.concurrencyStamp,
        permissionName: 'Trade',
      }),
      { expectedUserId: 'alice', expectedTenantId: 't1' },
    );
    expect(vi.mocked(updateMenu).mock.calls[0][1]).not.toHaveProperty(
      'anyPermissionNames',
    );
  });

  it('清除必需项后提示可能扩大显示范围，仍显示模板的任一条件', async () => {
    openEditor();
    const preview = await expandOptions();
    const field = screen
      .getByLabelText('必需权限')
      .closest<HTMLElement>('.ant-select');
    if (!field) throw new Error('未找到必需权限选择框');
    const clear = within(field).getByLabelText('close-circle');
    fireEvent.click(clear);
    expect(await screen.findByText(/可能扩大菜单的显示范围/)).toBeVisible();
    expect(preview.getByText('满足任一')).toBeVisible();
    expect(preview.queryByText('必须具备')).toBeNull();
    expect(preview.getByText('修改订单')).toBeVisible();
    fireEvent.click(screen.getByRole('button', { name: '保存菜单' }));
    await waitFor(() =>
      expect(updateMenu).toHaveBeenCalledWith(
        node.id,
        expect.objectContaining({ permissionName: null }),
        { expectedUserId: 'alice', expectedTenantId: 't1' },
      ),
    );
  });

  it('必需权限已在模板列表时说明只需同一项', async () => {
    openEditor({ ...node, permissionName: 'Orders.Read' });
    const preview = await expandOptions();
    expect(preview.getByText('必须具备')).toBeVisible();
    expect(preview.getAllByText('查看订单')).toHaveLength(1);
    expect(screen.getByText('其他可选权限')).toBeVisible();
    expect(screen.queryByText('还需任一')).toBeNull();
  });
});
