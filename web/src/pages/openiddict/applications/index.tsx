import { DownOutlined, PlusOutlined } from '@ant-design/icons';
import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { Link, useAccess } from '@umijs/max';
import { App, Button, Dropdown, Flex, type MenuProps } from 'antd';
import { useEffect, useState } from 'react';
import {
  deleteOpenIddictApplication,
  getOpenIddictScopeAll,
  type OpenIddictApplicationDto,
  type OpenIddictScopeLookupDto,
  queryOpenIddictApplications,
} from '@/abp/openIddictApplications';
import PermissionModal from '@/components/PermissionModal';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import { useMenuPaths } from '@/hooks/useMenuPaths';
import { clientTypes, consentTypes } from './applicationTypes';
import AppFormModal from './components/AppFormModal';
import GenerateTokenModal from './components/GenerateTokenModal';
import TokenLifetimeDrawer from './components/TokenLifetimeDrawer';

type Detail = {
  kind: 'permissions' | 'lifetime' | 'token';
  record: OpenIddictApplicationDto;
};

function supportsClientCredentials(record: OpenIddictApplicationDto) {
  return (
    record.clientType === 'confidential' && record.allowClientCredentialsFlow
  );
}

export default function ApplicationsPage() {
  const { message, modal } = App.useApp();
  const access = useAccess();
  const paths = useMenuPaths();
  const tokenPath = '/administration/openiddict/token-management';
  const [detail, setDetail] = useState<Detail>();
  const closeDetail = () => setDetail(undefined);
  const [scopeOptions, setScopeOptions] = useState<OpenIddictScopeLookupDto[]>(
    [],
  );
  const canManagePermissions = access.canManageOpenIddictApplicationPermissions;
  const canCreateApplication =
    access.canCreateOpenIddictApplication && canManagePermissions;
  const canEditApplication =
    access.canUpdateOpenIddictApplication && canManagePermissions;

  const canLoadScopes =
    access.canManageOpenIddictScopes &&
    (canCreateApplication || canEditApplication);
  useEffect(() => {
    if (!canLoadScopes) {
      setScopeOptions([]);
      return;
    }
    let current = true;
    getOpenIddictScopeAll()
      .then(({ items }) => {
        if (current) setScopeOptions(items ?? []);
      })
      .catch(() => {
        if (current) message.warning('作用域列表加载失败');
      });
    return () => {
      current = false;
    };
  }, [canLoadScopes, message]);

  function renderActions(record: OpenIddictApplicationDto) {
    const name = record.clientId || record.displayName || record.id;
    const items: MenuProps['items'] = [];
    if (access.canManageOpenIddictTokens && paths.has(tokenPath)) {
      items.push({
        key: 'tokens',
        label: (
          <Link
            to={`${tokenPath}?applicationId=${encodeURIComponent(record.id)}`}
          >
            令牌与授权
          </Link>
        ),
      });
    }
    if (canManagePermissions && record.clientId)
      items.push({
        key: 'permissions',
        label: '权限',
        onClick: () => setDetail({ kind: 'permissions', record }),
      });
    items.push({
      key: 'lifetime',
      label: 'Token 生命周期',
      onClick: () => setDetail({ kind: 'lifetime', record }),
    });
    if (
      access.canGenerateOpenIddictAccessToken &&
      supportsClientCredentials(record)
    )
      items.push({
        key: 'token',
        label: '生成 Access Token',
        onClick: () => setDetail({ kind: 'token', record }),
      });
    if (access.canDeleteOpenIddictApplication)
      items.push(
        { type: 'divider' },
        {
          key: 'delete',
          danger: true,
          label: '删除',
          onClick: () => {
            modal.confirm({
              title: `删除应用“${name}”？`,
              okText: '删除',
              okButtonProps: { danger: true },
              cancelText: '取消',
              focusable: { autoFocusButton: 'cancel' },
              onOk: async () => {
                await deleteOpenIddictApplication(record.id);
                message.success('已删除');
                list.refresh();
              },
            });
          },
        },
      );
    return (
      <Flex align="center" gap={12} style={{ height: '100%' }}>
        {canEditApplication && (
          <AppFormModal
            title="编辑应用"
            trigger={
              <Button
                type="link"
                size="small"
                style={{ paddingInline: 0 }}
                aria-label={`编辑 ${name}`}
              >
                编辑
              </Button>
            }
            isEdit
            record={record}
            scopeOptions={canLoadScopes ? scopeOptions : []}
            onSuccess={() => list.refresh()}
          />
        )}
        {items.length === 1 ? (
          <Button
            type="link"
            size="small"
            style={{ paddingInline: 0 }}
            aria-label={`Token 生命周期 ${name}`}
            onClick={() => setDetail({ kind: 'lifetime', record })}
          >
            Token 生命周期
          </Button>
        ) : (
          <Dropdown menu={{ items }} trigger={['click']} autoFocus>
            <Button
              type="link"
              size="small"
              style={{ paddingInline: 0 }}
              aria-label={`更多操作 ${name}`}
              aria-haspopup="menu"
            >
              更多 <DownOutlined aria-hidden />
            </Button>
          </Dropdown>
        )}
      </Flex>
    );
  }

  const columns: ProColumns<OpenIddictApplicationDto>[] = [
    { title: '客户端 ID', dataIndex: 'clientId', sorter: true, minWidth: 168 },
    { title: '显示名', dataIndex: 'displayName', sorter: true, minWidth: 166 },
    {
      title: '客户端类型',
      dataIndex: 'clientType',
      sorter: true,
      valueEnum: clientTypes,
      minWidth: 120,
    },
    {
      title: '同意方式',
      dataIndex: 'consentType',
      sorter: true,
      valueEnum: consentTypes,
      minWidth: 106,
    },
    {
      title: '操作',
      valueType: 'option',
      width: 148,
      fixed: 'right',
      render: (_, record) => renderActions(record),
    },
  ];
  const list = useProQuery(queryOpenIddictApplications, {
    name: '接入应用',
    remember: true,
    columns,
    search: { placeholder: '搜索客户端 ID 或显示名' },
  });

  return (
    <PageContainer>
      <div className="admin-table-toolbar">
        {list.searchBox}
        {canCreateApplication && (
          <AppFormModal
            title="新建应用"
            trigger={
              <Button type="primary" icon={<PlusOutlined aria-hidden />}>
                新建应用
              </Button>
            }
            isEdit={false}
            scopeOptions={canLoadScopes ? scopeOptions : []}
            onSuccess={() => list.refresh()}
          />
        )}
      </div>
      <ProTable<OpenIddictApplicationDto>
        {...listDefaults}
        aria-label="接入应用"
        rowKey="id"
        columns={columns}
        pagination={{ defaultPageSize: 10, hideOnSinglePage: true }}
        {...list.queryProps}
      />

      {detail?.kind === 'permissions' &&
        canManagePermissions &&
        detail.record.clientId && (
          <PermissionModal
            open
            title={`权限 - ${detail.record.clientId}`}
            providerName="C"
            providerKey={detail.record.clientId}
            onClose={closeDetail}
          />
        )}
      {detail?.kind === 'lifetime' && (
        <TokenLifetimeDrawer
          applicationId={detail.record.id}
          clientId={detail.record.clientId}
          canUpdate={access.canUpdateOpenIddictApplication}
          onClose={closeDetail}
        />
      )}
      {detail?.kind === 'token' &&
        access.canGenerateOpenIddictAccessToken &&
        supportsClientCredentials(detail.record) && (
          <GenerateTokenModal
            applicationId={detail.record.id}
            clientId={detail.record.clientId}
            assignedScopes={detail.record.scopes ?? []}
            onClose={closeDetail}
          />
        )}
    </PageContainer>
  );
}
