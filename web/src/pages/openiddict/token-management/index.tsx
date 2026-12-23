import { ClearOutlined, StopOutlined } from '@ant-design/icons';
import {
  ModalForm,
  PageContainer,
  type ProColumns,
  ProFormSelect,
  ProFormText,
  ProTable,
  QueryFilter,
} from '@ant-design/pro-components';
import { useAccess, useSearchParams } from '@umijs/max';
import { App, Button, Grid, Popconfirm, Space, Tabs, Tag } from 'antd';
import React, { useState } from 'react';
import { queryOpenIddictApplications } from '@/abp/openIddictApplications';
import {
  type OpenIddictAuthorizationDto,
  type OpenIddictTokenDto,
  pruneOpenIddictTokens,
  queryOpenIddictAuthorizations,
  queryOpenIddictTokens,
  revokeOpenIddictAuthorization,
  revokeOpenIddictToken,
  revokeOpenIddictTokensBySubject,
} from '@/abp/openIddictTokens';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import UserNameWithId from '@/components/UserNameWithId';
import { useEmployeeDirectoryRefresh } from '@/hooks/useEmployeeDirectoryRefresh';
import { formatForDisplay } from '@/utils/time';

const statuses: Record<string, { text: string; color: string }> = {
  valid: { text: '有效', color: 'success' },
  active: { text: '生效中', color: 'success' },
  revoked: { text: '已吊销', color: 'error' },
  rejected: { text: '已拒绝', color: 'error' },
  redeemed: { text: '已兑换', color: 'default' },
  expired: { text: '已过期', color: 'warning' },
  inactive: { text: '未激活', color: 'warning' },
};

const tokenLabel = (type?: string | null) => {
  const short = type?.replace(
    /^urn:(?:ietf|openiddict):params:oauth:token-type:/,
    '',
  );
  const labels: Record<string, string> = {
    access_token: '访问令牌',
    refresh_token: '刷新令牌',
    id_token: '身份令牌',
    authorization_code: '授权码',
    device_code: '设备码',
    user_code: '用户码',
  };
  return short ? (labels[short] ?? short) : '—';
};

const statusTag = (status?: string | null) =>
  status ? (
    <Tag title={status} color={statuses[status]?.color}>
      {statuses[status]?.text ?? status}
    </Tag>
  ) : (
    '-'
  );

const userColumn = {
  sorter: true,
  title: '用户名',
  dataIndex: 'userDisplayName',
  width: 132,
  render: (
    _: React.ReactNode,
    row: OpenIddictTokenDto | OpenIddictAuthorizationDto,
  ) => <UserNameWithId id={row.subject} name={row.userDisplayName} />,
};

const search = {
  label: '搜索当前列表',
  placeholder: '搜索用户名、用户 ID 或应用',
};

const TokenManagement: React.FC = () => {
  const compact = Grid.useBreakpoint().xs;
  const { message } = App.useApp();
  const access = useAccess();
  const [params, setParams] = useSearchParams();
  const applicationId = params.get('applicationId');
  const [showScope, setShowScope] = useState(false);
  const appSearch = React.useRef<AbortController>(undefined);
  const [criteria, setCriteria] = useState<{
    subject?: string;
    application?: { value: string; label: string };
  }>({});
  const canChooseApp = access.canManageOpenIddictApplications && !applicationId;
  const filter = {
    subject: criteria.subject,
    applicationId: canChooseApp
      ? criteria.application?.value
      : applicationId || undefined,
  };
  const scope = JSON.stringify(filter);
  React.useEffect(() => {
    if (!canChooseApp) setCriteria(({ subject }) => ({ subject }));
    return () => appSearch.current?.abort();
  }, [canChooseApp]);

  const tokenColumns: ProColumns<OpenIddictTokenDto>[] = [
    userColumn,
    {
      sorter: true,
      title: '应用',
      dataIndex: 'applicationClientId',
      width: 136,
      ellipsis: true,
    },
    {
      sorter: true,
      title: '类型',
      dataIndex: 'type',
      width: 93,
      ellipsis: true,
      render: (_, r) => (
        <span title={r.type ?? undefined}>{tokenLabel(r.type)}</span>
      ),
    },
    {
      sorter: true,
      title: '状态',
      dataIndex: 'status',
      width: 85,
      render: (_, record) => statusTag(record.status),
    },
    {
      sorter: true,
      title: '过期时间',
      dataIndex: 'expirationDate',
      width: 162,
      valueType: 'dateTime',
      render: (_, r) => formatForDisplay(r.expirationDate),
    },
    {
      sorter: true,
      title: '签发时间',
      dataIndex: 'creationDate',
      width: 174,
      valueType: 'dateTime',
      render: (_, r) => formatForDisplay(r.creationDate),
    },
    {
      fixed: 'right' as const,
      title: '操作',
      valueType: 'option',
      width: 64,
      render: (_, record) =>
        record.status !== 'revoked' && access.canRevokeTokens
          ? [
              <Popconfirm
                key="revoke"
                title={`仅吊销这条${tokenLabel(record.type)}？`}
                description={
                  <div style={{ maxWidth: 320, overflowWrap: 'anywhere' }}>
                    {record.applicationClientId || record.applicationId} ·{' '}
                    {record.userDisplayName || record.subject}
                    <br />
                    令牌 ID {record.id}
                    <br />
                    过期时间 {formatForDisplay(record.expirationDate)}
                    <br />
                    已签发的自包含访问令牌可能在到期前仍有效。
                  </div>
                }
                okButtonProps={{ danger: true }}
                okText="吊销此令牌"
                cancelText="取消"
                onConfirm={async () => {
                  await revokeOpenIddictToken(record.id);
                  message.success('已吊销');
                  tokenGrid.refresh();
                }}
              >
                <Button
                  type="link"
                  size="small"
                  style={{ paddingInline: 0 }}
                  danger
                >
                  吊销
                </Button>
              </Popconfirm>,
            ]
          : ['-'],
    },
  ];

  const authColumns: ProColumns<OpenIddictAuthorizationDto>[] = [
    userColumn,
    {
      sorter: true,
      title: '应用',
      dataIndex: 'applicationClientId',
      width: 136,
      ellipsis: true,
    },
    {
      sorter: true,
      title: '状态',
      dataIndex: 'status',
      width: 100,
      render: (_, record) => statusTag(record.status),
    },
    {
      sorter: true,
      title: '授权范围',
      dataIndex: 'scopes',
      width: 180,
      ellipsis: true,
    },
    {
      sorter: true,
      title: '授权时间',
      dataIndex: 'creationDate',
      render: (_, r) => formatForDisplay(r.creationDate),
      width: 165,
      valueType: 'dateTime',
    },
    {
      fixed: 'right' as const,
      title: '操作',
      valueType: 'option',
      width: 64,
      render: (_, record) =>
        record.status !== 'revoked' && access.canRevokeTokens
          ? [
              <Popconfirm
                key="revoke"
                title="吊销整条授权及名下全部令牌？"
                description={
                  <div style={{ maxWidth: 320, overflowWrap: 'anywhere' }}>
                    {record.applicationClientId || record.applicationId} ·{' '}
                    {record.userDisplayName || record.subject}
                    <br />
                    授权 ID {record.id}
                    <br />
                    授权范围 {record.scopes || '—'}
                  </div>
                }
                okButtonProps={{ danger: true }}
                okText="吊销授权及令牌"
                cancelText="取消"
                onConfirm={async () => {
                  await revokeOpenIddictAuthorization(record.id);
                  message.success('已吊销');
                  authGrid.refresh();
                  tokenGrid.refresh();
                }}
              >
                <Button
                  type="link"
                  size="small"
                  style={{ paddingInline: 0 }}
                  danger
                >
                  吊销
                </Button>
              </Popconfirm>,
            ]
          : ['-'],
    },
  ];

  const sharedFilter = (
    <QueryFilter
      layout="inline"
      defaultCollapsed={false}
      collapseRender={false}
      onInit={(_, form) => form.setFieldsValue(criteria)}
      onReset={() => setCriteria({})}
      onFinish={async (values) => {
        setCriteria({
          subject: values.subject?.trim() || undefined,
          application: values.application,
        });
      }}
    >
      <ProFormText
        name="subject"
        label="用户 ID"
        placeholder="精确匹配用户 ID"
      />
      {canChooseApp && (
        <ProFormSelect
          name="application"
          label="应用"
          placeholder="全部"
          preserve={false}
          debounceTime={250}
          request={async ({ keyWords }) => {
            appSearch.current?.abort();
            const controller = new AbortController();
            appSearch.current = controller;
            const { items } = await queryOpenIddictApplications(
              {
                skipCount: 0,
                maxResultCount: 50,
                keyword: keyWords?.trim() || undefined,
                filters: [],
                sort: [],
              },
              controller.signal,
            );
            if (controller.signal.aborted) return [];
            return items.map(({ id, clientId }) => ({
              value: id,
              label: clientId ?? id,
            }));
          }}
          fieldProps={{
            showSearch: true,
            filterOption: false,
            labelInValue: true,
          }}
        />
      )}
    </QueryFilter>
  );

  const tabExtra = (
    <Space wrap>
      <Button
        aria-expanded={showScope}
        onClick={() => setShowScope(!showScope)}
      >
        {showScope ? '收起范围' : '限定范围'}
      </Button>
      {access.canRevokeTokens ? (
        <ModalForm<{ subject: string }>
          title="按用户吊销全部令牌"
          width={480}
          trigger={
            <Button icon={<StopOutlined />}>
              {filter.applicationId ? '按用户吊销（所有应用）' : '按用户吊销'}
            </Button>
          }
          modalProps={{ destroyOnHidden: true }}
          initialValues={{ subject: '' }}
          submitter={{
            searchConfig: { submitText: '确认吊销所有应用令牌' },
            submitButtonProps: { danger: true },
          }}
          onFinish={async (values) => {
            if (!access.canRevokeTokens) return false;
            const subject = (values.subject ?? '').trim();
            if (!subject) {
              message.warning('请输入用户 ID');
              return false;
            }
            const count = await revokeOpenIddictTokensBySubject(subject);
            message.success(`已吊销 ${count} 个令牌`);
            tokenGrid.refresh();
            authGrid.refresh();
            return true;
          }}
        >
          <p>
            此操作跨越所有应用，不受当前列表筛选限制。已签发的自包含访问令牌可能在到期前仍有效。
          </p>
          <ProFormText
            name="subject"
            label="用户 ID"
            placeholder="用户 ID"
            rules={[{ required: true, message: '请输入用户 ID' }]}
          />
        </ModalForm>
      ) : null}
      {access.canPruneTokens ? (
        <Popconfirm
          key="prune"
          title="清理全部过期令牌与授权？"
          onConfirm={async () => {
            const result = await pruneOpenIddictTokens();
            message.success(
              `已清理 ${result.prunedTokens} 个令牌、${result.prunedAuthorizations} 个授权`,
            );
            tokenGrid.refresh();
            authGrid.refresh();
          }}
        >
          <Button icon={<ClearOutlined />}>清理过期</Button>
        </Popconfirm>
      ) : null}
    </Space>
  );

  const tokenGrid = useProQuery<OpenIddictTokenDto>(
    (input, signal) => queryOpenIddictTokens(filter, input, signal),
    {
      name: '令牌',
      remember: true,
      columns: tokenColumns,
      search,
      recordId: scope,
    },
  );
  const authGrid = useProQuery<OpenIddictAuthorizationDto>(
    (input, signal) => queryOpenIddictAuthorizations(filter, input, signal),
    {
      name: '授权',
      remember: true,
      columns: authColumns,
      search,
      recordId: scope,
    },
  );

  useEmployeeDirectoryRefresh(
    access.canManageUsers ? tokenGrid.refresh : undefined,
  );
  useEmployeeDirectoryRefresh(
    access.canManageUsers ? authGrid.refresh : undefined,
  );

  return (
    <PageContainer>
      {applicationId && (
        <Space wrap style={{ marginBottom: 12 }}>
          <span>仅查看应用 ID {applicationId} 的令牌和授权</span>
          <Button type="link" onClick={() => setParams({}, { replace: true })}>
            查看全部应用
          </Button>
        </Space>
      )}
      {(criteria.subject || (canChooseApp && criteria.application)) && (
        <Space wrap style={{ marginBottom: 8, overflowWrap: 'anywhere' }}>
          {criteria.subject && <span>用户 ID {criteria.subject}</span>}
          {canChooseApp && criteria.application && (
            <span title={criteria.application.value}>
              应用 {criteria.application.label}
            </span>
          )}
          <Button
            type="link"
            onClick={() => {
              setCriteria({});
              setShowScope(false);
            }}
          >
            清除限定
          </Button>
        </Space>
      )}
      {showScope && sharedFilter}
      {compact && tabExtra}
      <Tabs
        tabBarExtraContent={compact ? undefined : tabExtra}
        items={[
          {
            key: 'tokens',
            label: '令牌',
            children: (
              <>
                <div className="admin-table-toolbar">{tokenGrid.searchBox}</div>
                <ProTable<OpenIddictTokenDto>
                  key={scope}
                  {...listDefaults}
                  aria-label="令牌"
                  scroll={{ x: 846 }}
                  rowKey="id"
                  columns={tokenColumns}
                  pagination={{
                    ...listDefaults.pagination,
                    defaultPageSize: 10,
                  }}
                  {...tokenGrid.queryProps}
                />
              </>
            ),
          },
          {
            key: 'authorizations',
            label: '授权',
            children: (
              <>
                <div className="admin-table-toolbar">{authGrid.searchBox}</div>
                <ProTable<OpenIddictAuthorizationDto>
                  key={scope}
                  {...listDefaults}
                  aria-label="授权"
                  scroll={{ x: 777 }}
                  rowKey="id"
                  columns={authColumns}
                  pagination={{
                    ...listDefaults.pagination,
                    defaultPageSize: 10,
                  }}
                  {...authGrid.queryProps}
                />
              </>
            ),
          },
        ]}
      />
    </PageContainer>
  );
};

export default TokenManagement;
