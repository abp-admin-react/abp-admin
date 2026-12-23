import { type ProColumns, ProTable } from '@ant-design/pro-components';
import { querySecurityLogs, type SecurityLogDto } from '@/abp/identityAdmin';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

import { scopeLoginQuery } from '../loginQuery';
import LoginSecurityPage from '../LoginSecurityPage';

export function SecurityLogList({ loginName }: { loginName?: string }) {
  const columns: ProColumns<SecurityLogDto>[] = [
    {
      sorter: { multiple: 100 },
      title: '时间',
      dataIndex: 'creationTime',
      valueType: 'dateTime',
    },
    { sorter: { multiple: 101 }, title: '操作', dataIndex: 'action' },
    {
      sorter: { multiple: 99 },
      title: '用户',
      dataIndex: 'userName',
      search: !loginName,
      hideInTable: !!loginName,
    },
    { sorter: { multiple: 98 }, title: '应用', dataIndex: 'applicationName' },
    {
      sorter: { multiple: 97 },
      title: '身份',
      dataIndex: 'identity',
      valueEnum: { Identity: 'Identity', OpenIddict: 'OpenIddict' },
    },
    { sorter: { multiple: 96 }, title: '客户端', dataIndex: 'clientId' },
    { sorter: { multiple: 95 }, title: 'IP', dataIndex: 'clientIpAddress' },
  ];

  const grid = useProQuery<SecurityLogDto>(
    (input, signal) =>
      querySecurityLogs(scopeLoginQuery(input, 'userName', loginName), signal),
    {
      name: '安全日志',
      remember: !loginName,
      columns,
    },
  );

  return (
    <>
      {loginName && (
        <p>仅显示登录名为「{loginName}」的记录，含失败的登录尝试。</p>
      )}
      <div className="admin-table-toolbar">{grid.searchBox}</div>
      <ProTable<SecurityLogDto>
        {...listDefaults}
        aria-label="安全日志"
        rowKey="id"
        columns={columns}
        pagination={{ ...listDefaults.pagination, defaultPageSize: 10 }}
        {...grid.queryProps}
      />
    </>
  );
}

export default function Page() {
  return (
    <LoginSecurityPage>
      <SecurityLogList />
    </LoginSecurityPage>
  );
}
