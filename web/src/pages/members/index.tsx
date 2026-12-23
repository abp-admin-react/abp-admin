import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { Link, useAccess, useModel, useSearchParams } from '@umijs/max';
import { App, Button, Modal, Space, Tag, Tooltip } from 'antd';
import {
  changeMemberStatus,
  type MemberRowDto as Member,
  queryMembers,
  unlinkMember,
} from '@/abp/members';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import UserNameWithId from '@/components/UserNameWithId';
import { useEmployeeDirectoryRefresh } from '@/hooks/useEmployeeDirectoryRefresh';
import { useMenuPaths } from '@/hooks/useMenuPaths';
import { isNotFound } from '@/requestErrorConfig';

const time = new Intl.DateTimeFormat('zh-CN', {
  dateStyle: 'medium',
  timeStyle: 'short',
  timeZone: 'UTC',
});

function Members({ memberId }: { memberId: string | null }) {
  const { message } = App.useApp();
  const { canChangeMemberStatus, canUnlinkMember, canManageUsers } =
    useAccess();
  const paths = useMenuPaths();
  const canOpenEmployee =
    canManageUsers && paths.has('/administration/identity/users');
  const { initialState } = useModel('@@initialState');
  const operatorId = initialState?.currentUser?.userid;
  const [modal, dialogs] = Modal.useModal();
  const employeePath = (id: string) =>
    `/administration/identity/users?employeeId=${encodeURIComponent(id)}`;
  function confirm(member: Member, unlink: boolean) {
    const action = unlink
      ? '解除关联'
      : member.isEnabled
        ? '冻结会员'
        : '解冻会员';
    const employee = member.employeeDisplayName
      ? `${member.employeeDisplayName}（${member.employeeId}）`
      : member.employeeId;
    modal.confirm({
      title: `${action}？`,
      okText: action,
      cancelText: '取消',
      okButtonProps: { danger: unlink || member.isEnabled },
      content: (
        <>
          <p>
            {member.nickname} · {member.maskedEmail}
          </p>
          <p>会员 ID {member.id}</p>
          {unlink
            ? `将解除与员工 ${employee} 的关联。两个账号、密码和权限均保留。`
            : member.isEnabled
              ? '该会员的所有登录会话和关联码将失效。员工后台准入保持不变。'
              : '该会员可重新登录会员端，不会获得后台准入。'}
        </>
      ),
      onOk: async () => {
        try {
          if (unlink) {
            await unlinkMember(member.id, {
              employeeId: member.employeeId,
              expectedVersion: member.version,
            });
          } else {
            await changeMemberStatus(member.id, {
              enabled: !member.isEnabled,
              expectedVersion: member.version,
            });
          }
          message.success(
            unlink
              ? '已解除关联'
              : member.isEnabled
                ? '已冻结会员'
                : '已解冻会员',
          );
        } catch (error) {
          if (isNotFound(error))
            message.warning('该会员已不存在，请刷新后重试。');
        } finally {
          list.refresh();
        }
      },
    });
  }
  const columns: ProColumns<Member>[] = [
    { dataIndex: 'id', title: '会员 ID', hideInTable: true },
    {
      dataIndex: 'nickname',
      sorter: true,
      title: '会员昵称',
      minWidth: 136,
      ellipsis: true,
      render: (_, data) =>
        data && (
          <Button
            type="link"
            size="small"
            style={{ maxWidth: '100%', paddingInline: 0 }}
            onClick={() =>
              modal.info({
                title: '会员资料',
                okText: '关闭',
                content: (
                  <>
                    <p>
                      会员{' '}
                      <UserNameWithId
                        id={data.id}
                        name={data.nickname}
                        kind="会员"
                      />
                    </p>
                    <p>邮箱 {data.maskedEmail}</p>
                    <p>
                      会员状态{' '}
                      <Tag color={data.isEnabled ? 'success' : 'warning'}>
                        {data.isEnabled ? '正常' : '已冻结'}
                      </Tag>
                    </p>
                    {data.creationTime && (
                      <p>
                        注册时间（UTC）{' '}
                        {time.format(new Date(data.creationTime))}
                      </p>
                    )}
                    {canOpenEmployee && data.employeeId ? (
                      <p>
                        关联员工{' '}
                        <UserNameWithId
                          id={data.employeeId}
                          name={data.employeeDisplayName}
                          kind="员工"
                        />
                        <Link to={employeePath(data.employeeId)}>查看员工</Link>
                      </p>
                    ) : (
                      <p>{data.isLinked ? '已关联员工' : '未关联员工'}</p>
                    )}
                  </>
                ),
              })
            }
          >
            <span style={{ overflow: 'hidden', textOverflow: 'ellipsis' }}>
              {data.nickname}
            </span>
          </Button>
        ),
    },
    {
      dataIndex: 'maskedEmail',
      search: false,
      sorter: false,
      title: '会员邮箱',
      minWidth: 164,
    },
    {
      dataIndex: 'isEnabled',
      sorter: true,
      title: '会员状态',
      width: 124,
      valueEnum: { true: '正常', false: '已冻结' },
      render: (_, data) =>
        data && (
          <Tag color={data.isEnabled ? 'success' : 'warning'}>
            {data.isEnabled ? '正常' : '已冻结'}
          </Tag>
        ),
    },
    {
      dataIndex: 'isLinked',
      search: false,
      sorter: false,
      title: '员工关联',
      width: canOpenEmployee ? 152 : 108,
      render: (_, data) =>
        data &&
        (canOpenEmployee && data.employeeId ? (
          <Tooltip title={`员工 ID ${data.employeeId}`}>
            <Link to={employeePath(data.employeeId)}>
              {data.employeeId === operatorId ? '本人' : '已关联'} · 查看员工
            </Link>
          </Tooltip>
        ) : data.isLinked ? (
          '已关联'
        ) : (
          '未关联'
        )),
    },
    {
      dataIndex: 'creationTime',
      sorter: true,
      title: '注册时间（UTC）',
      width: 194,
      defaultSortOrder: 'descend',
      renderText: (value) => (value ? time.format(new Date(value)) : ''),
    },
  ];
  if (canChangeMemberStatus || canUnlinkMember) {
    columns.push({
      key: 'actions',
      fixed: 'right',
      valueType: 'option',
      title: '操作',
      width: canUnlinkMember ? 170 : 98,
      render: (_, data) => {
        if (!data || (operatorId && data.employeeId === operatorId))
          return null;
        return (
          <Space size={4}>
            {canChangeMemberStatus && (
              <Button
                type="link"
                danger={data.isEnabled}
                size="small"
                onClick={() => confirm(data, false)}
              >
                {data.isEnabled ? '冻结' : '解冻'}
              </Button>
            )}
            {canUnlinkMember && data.employeeId && (
              <Button
                type="link"
                size="small"
                onClick={() => confirm(data, true)}
              >
                解除关联
              </Button>
            )}
          </Space>
        );
      },
    });
  }
  const list = useProQuery(queryMembers, {
    name: '会员管理',
    remember: true,
    columns,
    initialFilters: memberId
      ? [
          {
            field: 'id',
            join: 'and',
            conditions: [{ op: 'eq', value: memberId }],
          },
        ]
      : [],
    search: {
      label: '搜索会员昵称或会员 ID',
      placeholder: '搜索会员昵称或会员 ID',
    },
    kinds: { creationTime: 'date', isEnabled: 'boolean' },
  });
  useEmployeeDirectoryRefresh(canManageUsers ? list.refresh : undefined);
  return (
    <PageContainer
      title="会员管理"
      content={
        canOpenEmployee
          ? '这里只管理会员端登录。员工准入和岗位角色请在员工账号中设置。'
          : '这里只管理会员端登录，冻结或解冻会员不改变后台准入。'
      }
    >
      {dialogs}
      <div className="admin-table-toolbar">{list.searchBox}</div>
      <ProTable<Member>
        {...listDefaults}
        aria-label="会员管理"
        columns={columns}
        {...list.queryProps}
        rowKey="id"
      />
    </PageContainer>
  );
}

export default function MembersPage() {
  const { initialState } = useModel('@@initialState');
  const access = useAccess();
  const [params] = useSearchParams();
  const memberId = params.get('memberId');
  if (!access.canViewMembers) return null;
  const scope = JSON.stringify([
    initialState?.currentTenant?.id,
    initialState?.currentUser?.userid,
    initialState?.sessionGeneration,
    initialState?.menuRevision,
    initialState?.dataScopeVersion,
    memberId,
    access.canManageUsers,
    access.canChangeMemberStatus,
    access.canUnlinkMember,
  ]);
  return <Members key={scope} memberId={memberId} />;
}
