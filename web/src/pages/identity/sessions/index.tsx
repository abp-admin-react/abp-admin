import {
  ModalForm,
  type ProColumns,
  ProFormSelect,
  ProFormText,
  ProTable,
} from '@ant-design/pro-components';
import { useAccess } from '@umijs/max';
import { App, Button, Modal, Popconfirm } from 'antd';
import { searchUserOptions } from '@/abp/identity';
import {
  type IdentitySessionDto,
  querySessions,
  revokeAllSessionsByUser,
  revokeSession,
} from '@/abp/identityAdmin';
import { userOption } from '@/abp/userNickname';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import UserNameWithId from '@/components/UserNameWithId';
import { useEmployeeDirectoryRefresh } from '@/hooks/useEmployeeDirectoryRefresh';
import { formatForDisplay } from '@/utils/time';
import { uuidPattern } from '@/utils/uuid';
import { scopeLoginQuery } from '../loginQuery';
import LoginSecurityPage from '../LoginSecurityPage';

export function SessionList({
  employeeId,
  employeeLabel,
}: {
  employeeId?: string;
  employeeLabel?: string;
}) {
  const { message } = App.useApp();
  const access = useAccess();
  const [modal, dialogs] = Modal.useModal();

  const columns: ProColumns<IdentitySessionDto>[] = [
    {
      sorter: true,
      title: '员工昵称',
      dataIndex: 'userDisplayName',
      hideInTable: !!employeeId,
      width: 164,
      render: (_, { userDisplayName, userId }) => (
        <UserNameWithId
          id={userId}
          name={userDisplayName || '未设置昵称'}
          kind="员工"
        />
      ),
    },
    {
      title: '员工 ID',
      dataIndex: 'userId',
      hideInTable: true,
      search: !employeeId,
    },
    {
      sorter: true,
      title: '最近访问',
      dataIndex: 'lastAccessed',
      valueType: 'dateTime',
      width: 185,
      render: (_, row) =>
        row.lastAccessed ? formatForDisplay(row.lastAccessed) : '暂无记录',
    },
    {
      sorter: true,
      title: '设备',
      dataIndex: 'device',
      width: 110,
      ellipsis: true,
      render: (_, row) => (
        <span title={row.deviceInfo || row.device}>{row.device || '—'}</span>
      ),
    },
    {
      sorter: true,
      title: '客户端',
      dataIndex: 'clientId',
      width: 132,
      ellipsis: true,
    },
    {
      sorter: true,
      title: 'IP',
      dataIndex: 'ipAddresses',
      width: 140,
      ellipsis: true,
    },
    {
      title: '归属地',
      dataIndex: 'ipRegion',
      search: false,
      width: 110,
      render: (_, row) => row.ipRegion ?? '—',
    },
    {
      sorter: true,
      title: '登录时间',
      dataIndex: 'signedIn',
      valueType: 'dateTime',
      width: 185,
      render: (_, row) => formatForDisplay(row.signedIn),
    },
    {
      sorter: true,
      title: '会话 ID',
      dataIndex: 'sessionId',
      ellipsis: true,
      copyable: true,
      width: 172,
    },
    ...(access.canRevokeSessions
      ? ([
          {
            fixed: 'right' as const,
            width: 72,
            title: '操作',
            valueType: 'option',
            render: (_, record) => [
              <Popconfirm
                key="revoke"
                title="仅撤销这条会话？"
                description={
                  <div style={{ maxWidth: 270, overflowWrap: 'anywhere' }}>
                    <strong>
                      {employeeLabel || record.userDisplayName || record.userId}
                    </strong>{' '}
                    · {record.device || '未知设备'} ·{' '}
                    {record.clientId || '未知客户端'}
                    <br />
                    最近访问 {formatForDisplay(record.lastAccessed)}
                    <br />
                    会话 ID {record.sessionId}
                    <br />
                    此会话下次请求时下线，其他会话不受影响。
                  </div>
                }
                okText="撤销此会话"
                cancelText="取消"
                okButtonProps={{ danger: true }}
                onConfirm={async () => {
                  await revokeSession(record.id);
                  message.success('已撤销');
                  grid.refresh();
                }}
              >
                <Button
                  type="link"
                  size="small"
                  style={{ paddingInline: 0 }}
                  danger
                >
                  撤销
                </Button>
              </Popconfirm>,
            ],
          },
        ] as ProColumns<IdentitySessionDto>[])
      : []),
  ];

  const grid = useProQuery<IdentitySessionDto>(
    (input, signal) =>
      querySessions(scopeLoginQuery(input, 'userId', employeeId), signal),
    {
      name: '在线会话',
      remember: !employeeId,
      columns,
      kinds: { userId: 'uuid' },
      search: employeeId
        ? undefined
        : { placeholder: '搜索员工昵称、ID 或设备' },
    },
  );
  useEmployeeDirectoryRefresh(access.canManageUsers ? grid.refresh : undefined);

  return (
    <>
      {dialogs}
      <div className="admin-table-toolbar">
        {grid.searchBox}
        {employeeId && access.canRevokeSessions && (
          <Button
            danger
            onClick={() =>
              modal.confirm({
                title: `让「${employeeLabel ?? employeeId}」的全部会话下线？`,
                content: '该员工在所有设备上的现有会话都将失效，仍可重新登录。',
                okText: '确认全部下线',
                cancelText: '取消',
                okButtonProps: { danger: true },
                focusable: { autoFocusButton: 'cancel' },
                onOk: async () => {
                  await revokeAllSessionsByUser(employeeId);
                  message.success('已吊销该员工全部会话');
                  grid.refresh();
                },
              })
            }
          >
            全部下线
          </Button>
        )}
        {!employeeId && access.canRevokeSessions && (
          <ModalForm
            key="revoke-all"
            title="按用户吊销全部会话"
            trigger={<Button danger>按用户吊销全部</Button>}
            width={480}
            submitter={{
              searchConfig: { submitText: '确认全部下线' },
              submitButtonProps: { danger: true },
            }}
            onFinish={async (values) => {
              await revokeAllSessionsByUser(values.userId);
              message.success('已吊销该用户全部会话');
              grid.refresh();
              return true;
            }}
          >
            <p>所选员工在所有设备上的现有会话都将失效，仍可重新登录。</p>
            {access.canManageUsers ? (
              <ProFormSelect
                name="userId"
                label="用户"
                showSearch
                debounceTime={300}
                rules={[{ required: true, message: '请选择用户' }]}
                request={async ({ keyWords }) => {
                  const result = await searchUserOptions(keyWords);
                  return (result.items || []).map(userOption);
                }}
              />
            ) : (
              <ProFormText
                name="userId"
                label="用户 ID"
                placeholder="可从会话表复制完整的用户 ID"
                rules={[
                  { required: true, message: '请输入用户 ID' },
                  {
                    pattern: uuidPattern,
                    message: '请输入带连字符的完整用户 ID',
                  },
                ]}
                fieldProps={{
                  autoCapitalize: 'none',
                  autoCorrect: 'off',
                  spellCheck: false,
                }}
              />
            )}
          </ModalForm>
        )}
      </div>
      <ProTable<IdentitySessionDto>
        {...listDefaults}
        aria-label="在线会话"
        scroll={{ x: employeeId ? 1106 : 1270 }}
        rowKey="id"
        columns={columns}
        pagination={{ ...listDefaults.pagination, defaultPageSize: 10 }}
        {...grid.queryProps}
      />
    </>
  );
}

export default function SessionsPage() {
  return (
    <LoginSecurityPage>
      <SessionList />
    </LoginSecurityPage>
  );
}
