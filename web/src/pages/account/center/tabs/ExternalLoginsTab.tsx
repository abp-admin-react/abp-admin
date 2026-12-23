import { type ProColumns, ProTable } from '@ant-design/pro-components';
import { App, Button, Space } from 'antd';
import type React from 'react';
import {
  linkExternalLogin,
  queryExternalLogins,
  removeExternalLogin,
  type UserLoginDto,
} from '@/abp/accountSecurity';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

const LINKABLE_PROVIDERS = ['GitHub', 'Microsoft', 'Weixin', 'Google'];

const ExternalLoginsTab: React.FC = () => {
  const { message } = App.useApp();

  const columns: ProColumns<UserLoginDto>[] = [
    { sorter: true, title: '提供方', dataIndex: 'loginProvider', width: 140 },
    {
      sorter: true,
      title: '显示名',
      dataIndex: 'providerDisplayName',
      width: 180,
    },
    {
      fixed: 'right' as const,
      title: '操作',
      render: (_, record) => (
        <Button
          type="link"
          danger
          size="small"
          onClick={async () => {
            await removeExternalLogin({
              loginProvider: record.loginProvider,
              providerKey: record.providerKey,
            });
            message.success('已解绑');
            grid.refresh();
          }}
        >
          解绑
        </Button>
      ),
    },
  ];
  const grid = useProQuery<UserLoginDto>(queryExternalLogins, {
    name: '外部登录',
    columns,
  });

  return (
    <Space orientation="vertical" style={{ width: '100%' }} size="middle">
      <Space wrap>
        {LINKABLE_PROVIDERS.map((provider) => (
          <Button key={provider} onClick={() => linkExternalLogin(provider)}>
            绑定 {provider}
          </Button>
        ))}
      </Space>

      <div className="admin-table-toolbar">{grid.searchBox}</div>
      <ProTable<UserLoginDto>
        {...listDefaults}
        aria-label="外部登录"
        rowKey={(data) =>
          JSON.stringify([data.loginProvider, data.providerKey])
        }
        columns={columns}
        {...grid.queryProps}
      />
    </Space>
  );
};

export default ExternalLoginsTab;
