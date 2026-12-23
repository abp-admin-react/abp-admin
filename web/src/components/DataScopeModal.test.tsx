import {
  act,
  fireEvent,
  render,
  screen,
  waitFor,
} from '@testing-library/react';
import { App as AntdApp, ConfigProvider } from 'antd';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import {
  DataScopePurpose,
  DataScopeType,
  type RoleDataScopeDto,
} from '@/abp/dataScope';
import DataScopeModal from './DataScopeModal';

const mocks = vi.hoisted(() => ({
  getRoleDataScopeByRoleName: vi.fn(),
  saveRoleDataScope: vi.fn(),
  getOrganizationUnits: vi.fn(),
}));

vi.mock('@umijs/max', () => ({ request: vi.fn() }));
vi.mock('@/abp/dataScope', async () => ({
  ...(await vi.importActual<typeof import('@/abp/dataScope')>(
    '@/abp/dataScope',
  )),
  getRoleDataScopeByRoleName: mocks.getRoleDataScopeByRoleName,
  saveRoleDataScope: mocks.saveRoleDataScope,
}));
vi.mock('@/abp/identityAdmin', () => ({
  getOrganizationUnits: mocks.getOrganizationUnits,
}));

function httpError(status: number) {
  return Object.assign(new Error(`HTTP ${status}`), { response: { status } });
}

function modal(roleName: string, onClose: () => void, allowEmployee = false) {
  return (
    <ConfigProvider theme={{ token: { motion: false } }}>
      <AntdApp>
        <DataScopeModal
          open
          title={`数据范围 - ${roleName}`}
          roleName={roleName}
          allowEmployee={allowEmployee}
          onClose={onClose}
        />
      </AntdApp>
    </ConfigProvider>
  );
}

const saveButton = () => screen.getByRole('button', { name: 'OK' });

describe('DataScopeModal', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    mocks.getOrganizationUnits.mockResolvedValue([]);
    mocks.saveRoleDataScope.mockResolvedValue({ id: 'scope-1' });
  });

  it('404 未配置时保持空选择，必须主动选择范围才能保存', async () => {
    mocks.getRoleDataScopeByRoleName.mockRejectedValue(httpError(404));
    const onClose = vi.fn();
    render(modal('new-role', onClose));

    expect(await screen.findByText('该角色尚未配置数据范围')).toBeTruthy();
    expect(screen.queryByRole('radio', { name: '员工' })).toBeNull();
    expect(screen.getByText('请选择数据范围类型')).toBeTruthy();
    expect(screen.queryByText('全部数据')).toBeNull();
    expect(mocks.getOrganizationUnits).not.toHaveBeenCalled();
    await waitFor(() => expect(saveButton()).toBeEnabled());
    fireEvent.click(saveButton());

    await waitFor(() =>
      expect(screen.getAllByText('请选择数据范围类型').length).toBeGreaterThan(
        1,
      ),
    );
    expect(mocks.saveRoleDataScope).not.toHaveBeenCalled();
    expect(onClose).not.toHaveBeenCalled();

    fireEvent.mouseDown(screen.getByRole('combobox'));
    fireEvent.click(await screen.findByText('仅本人数据'));
    fireEvent.click(saveButton());
    await waitFor(() =>
      expect(mocks.saveRoleDataScope).toHaveBeenCalledWith({
        roleName: 'new-role',
        scopeType: DataScopeType.SelfOnly,
        customOrganizationUnitIds: [],
      }),
    );
    expect(mocks.getOrganizationUnits).not.toHaveBeenCalled();
  });

  it('从业务切换到员工不沿用业务配置，选择指定部门只保存员工范围', async () => {
    mocks.getRoleDataScopeByRoleName
      .mockResolvedValueOnce({ scopeType: DataScopeType.All })
      .mockRejectedValueOnce(httpError(404));
    mocks.getOrganizationUnits.mockResolvedValue([
      { id: 'ou-1', displayName: '研发部', parentId: null },
    ]);
    render(modal('主管', vi.fn(), true));
    await screen.findByText('全部数据');
    fireEvent.click(screen.getByRole('radio', { name: '员工' }));
    await screen.findByText(/未配置范围时仅限本人，已选部门但无人匹配时为空/);
    expect(screen.queryByText('全部数据')).toBeNull();
    expect(mocks.getRoleDataScopeByRoleName).toHaveBeenLastCalledWith(
      '主管',
      DataScopePurpose.Employee,
    );
    fireEvent.mouseDown(screen.getByRole('combobox'));
    fireEvent.click(await screen.findByText('指定部门'));
    await screen.findByText('研发部');
    fireEvent.click(screen.getByText('全选'));
    fireEvent.click(saveButton());
    await waitFor(() =>
      expect(mocks.saveRoleDataScope).toHaveBeenCalledExactlyOnceWith({
        roleName: '主管',
        purpose: DataScopePurpose.Employee,
        scopeType: DataScopeType.Custom,
        customOrganizationUnitIds: ['ou-1'],
      }),
    );
  });

  it('员工读取迟到不能覆盖切回的业务范围', async () => {
    const read = Promise.withResolvers<Partial<RoleDataScopeDto>>();
    mocks.getRoleDataScopeByRoleName
      .mockResolvedValueOnce({ scopeType: DataScopeType.CurrentOu })
      .mockReturnValueOnce(read.promise)
      .mockResolvedValueOnce({ scopeType: DataScopeType.SelfOnly });
    render(modal('兼任', vi.fn(), true));
    await screen.findByText('仅当前组织单元');
    fireEvent.click(screen.getByRole('radio', { name: '员工' }));
    expect(saveButton()).toBeDisabled();
    fireEvent.click(screen.getByRole('radio', { name: '业务' }));
    await screen.findByText('仅本人数据');
    await act(async () => read.resolve({ scopeType: DataScopeType.All }));
    fireEvent.click(saveButton());
    await waitFor(() =>
      expect(mocks.saveRoleDataScope).toHaveBeenCalledExactlyOnceWith({
        roleName: '兼任',
        purpose: DataScopePurpose.Business,
        scopeType: DataScopeType.SelfOnly,
        customOrganizationUnitIds: [],
      }),
    );
  });

  it('指定部门树读取失败可重试，无可选部门时不能保存旧部门 ID', async () => {
    mocks.getRoleDataScopeByRoleName.mockResolvedValue({
      scopeType: DataScopeType.Custom,
      customOrganizationUnitIds: ['former-ou'],
    });
    mocks.getOrganizationUnits
      .mockRejectedValueOnce(httpError(403))
      .mockResolvedValueOnce([]);
    render(modal('主管', vi.fn()));
    await screen.findByText('加载部门失败');
    expect(saveButton()).toBeDisabled();
    fireEvent.click(screen.getByRole('button', { name: /重\s*试/ }));
    expect(
      await screen.findByText('暂无可选部门，请选择其他范围。'),
    ).toBeVisible();
    expect(saveButton()).toBeDisabled();
    expect(mocks.saveRoleDataScope).not.toHaveBeenCalled();
  });

  it('仅在选择自定义组织单元时加载部门树', async () => {
    mocks.getRoleDataScopeByRoleName.mockRejectedValue(httpError(404));
    mocks.getOrganizationUnits.mockResolvedValue([
      { id: 'ou-1', displayName: '研发部', parentId: null },
    ]);
    render(modal('custom-role', vi.fn()));
    await screen.findByText('该角色尚未配置数据范围');
    expect(mocks.getOrganizationUnits).not.toHaveBeenCalled();

    fireEvent.mouseDown(screen.getByRole('combobox'));
    fireEvent.click(await screen.findByText('自定义组织单元'));
    await waitFor(() =>
      expect(mocks.getOrganizationUnits).toHaveBeenCalledOnce(),
    );
    expect(await screen.findByText('研发部')).toBeTruthy();
  });

  it('已配置时回填真实范围并按原值保存，不误报未配置', async () => {
    mocks.getRoleDataScopeByRoleName.mockResolvedValue({
      id: 'scope-1',
      scopeType: DataScopeType.SelfOnly,
      customOrganizationUnitIds: [],
    });
    render(modal('existing-role', vi.fn()));

    expect(await screen.findByText('仅本人数据')).toBeTruthy();
    expect(screen.queryByText('该角色尚未配置数据范围')).toBeNull();
    await waitFor(() => expect(saveButton()).toBeEnabled());
    fireEvent.click(saveButton());

    await waitFor(() =>
      expect(mocks.saveRoleDataScope).toHaveBeenCalledWith({
        roleName: 'existing-role',
        scopeType: DataScopeType.SelfOnly,
        customOrganizationUnitIds: [],
      }),
    );
  });

  it.each([403, 500])(
    '读取 %d 时关闭且禁止保存，不当作未配置',
    async (status) => {
      mocks.getRoleDataScopeByRoleName.mockRejectedValue(httpError(status));
      const onClose = vi.fn();
      render(modal('existing-role', onClose));

      await waitFor(() => expect(onClose).toHaveBeenCalledOnce());
      expect(screen.queryByText('该角色尚未配置数据范围')).toBeNull();
      expect(saveButton()).toBeDisabled();
      fireEvent.click(saveButton());
      expect(mocks.saveRoleDataScope).not.toHaveBeenCalled();
    },
  );

  it('切换角色读取中禁止保存上一角色的范围', async () => {
    mocks.getRoleDataScopeByRoleName.mockResolvedValueOnce({
      id: 'scope-old',
      scopeType: DataScopeType.All,
      customOrganizationUnitIds: [],
    });
    const onClose = vi.fn();
    const view = render(modal('old-role', onClose));
    await waitFor(() => expect(saveButton()).toBeEnabled());

    const read = Promise.withResolvers<Partial<RoleDataScopeDto>>();
    mocks.getRoleDataScopeByRoleName.mockReturnValueOnce(read.promise);
    view.rerender(modal('next-role', onClose));
    expect(saveButton()).toBeDisabled();
    fireEvent.click(saveButton());
    expect(mocks.saveRoleDataScope).not.toHaveBeenCalled();
    expect(screen.queryByText('全部数据')).toBeNull();

    await act(async () => {
      read.resolve({ scopeType: DataScopeType.CurrentOu });
    });
    await waitFor(() => expect(saveButton()).toBeEnabled());
    expect(screen.getByText('仅当前组织单元')).toBeTruthy();
  });
});
