import { type ProColumns, ProTable } from '@ant-design/pro-components';
import { useAccess } from '@umijs/max';
import { App, Button, Select, Space, Typography } from 'antd';
import type React from 'react';
import { useEffect, useRef, useState } from 'react';
import {
  createDelegation,
  deleteDelegation,
  type IdentityUserDelegationDto,
  queryReceivedDelegations,
  querySentDelegations,
  startDelegation,
} from '@/abp/accountSecurity';
import { searchUserOptions } from '@/abp/identity';
import { applyImpersonatedTokens } from '@/abp/oidc';
import { userOption } from '@/abp/userNickname';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import { isNotFound } from '@/requestErrorConfig';

const DEFAULT_DELEGATION_DAYS = 7;
const DEFAULT_DELEGATION_MS = DEFAULT_DELEGATION_DAYS * 24 * 60 * 60 * 1000;

const DelegationTab: React.FC = () => {
  const { message } = App.useApp();
  const { canManageUsers } = useAccess();

  const receivedColumns: ProColumns<IdentityUserDelegationDto>[] = [
    {
      sorter: canManageUsers,
      search: canManageUsers,
      title: '来源用户',
      dataIndex: 'sourceUserName',
      render: (_, row) =>
        row.sourceUserName || (row.sourceUserId ? '未设置昵称' : '员工不可见'),
      width: 150,
    },
    {
      sorter: true,
      title: '结束',
      dataIndex: 'endTime',
      render: (_, row) => new Date(row.endTime).toLocaleString(),
    },
    {
      fixed: 'right' as const,
      title: '操作',
      render: (_, record: IdentityUserDelegationDto) =>
        record.isActive ? (
          <Button
            type="link"
            size="small"
            onClick={async () => {
              const tokens = await startDelegation(record.id);
              await applyImpersonatedTokens(tokens);
              message.success('已进入委托身份，即将刷新');
              window.location.reload();
            }}
          >
            进入委托
          </Button>
        ) : null,
    },
  ];
  const received = useProQuery<IdentityUserDelegationDto>(
    queryReceivedDelegations,
    {
      name: '收到的委托',
      columns: receivedColumns,
      kinds: { startTime: 'date', endTime: 'date' },
    },
  );

  const sentColumns: ProColumns<IdentityUserDelegationDto>[] = [
    {
      sorter: canManageUsers,
      search: canManageUsers,
      title: '目标用户',
      dataIndex: 'targetUserName',
      render: (_, row) =>
        row.targetUserName || (row.targetUserId ? '未设置昵称' : '员工不可见'),
      width: 150,
    },
    {
      sorter: true,
      title: '开始',
      dataIndex: 'startTime',
      width: 165,
      render: (_, row) => new Date(row.startTime).toLocaleString(),
    },
    {
      sorter: true,
      title: '结束',
      dataIndex: 'endTime',
      width: 165,
      render: (_, row) => new Date(row.endTime).toLocaleString(),
    },
    {
      fixed: 'right' as const,
      title: '操作',
      render: (_, record: IdentityUserDelegationDto) => (
        <Button
          type="link"
          danger
          size="small"
          onClick={async () => {
            await deleteDelegation(record.id);
            message.success('已删除');
            sent.refresh();
          }}
        >
          删除
        </Button>
      ),
    },
  ];
  const sent = useProQuery<IdentityUserDelegationDto>(querySentDelegations, {
    name: '发出的委托',
    columns: sentColumns,
    kinds: { startTime: 'date', endTime: 'date' },
  });

  return (
    <Space orientation="vertical" style={{ width: '100%' }} size="middle">
      <Typography.Title level={5}>委托给别人</Typography.Title>
      {canManageUsers && <CreateDelegation onCreated={sent.refresh} />}

      <div className="admin-table-toolbar">{sent.searchBox}</div>
      <ProTable<IdentityUserDelegationDto>
        {...listDefaults}
        aria-label="发出的委托"
        rowKey="id"
        columns={sentColumns}
        {...sent.queryProps}
      />

      <Typography.Title level={5}>别人委托给我</Typography.Title>

      <div className="admin-table-toolbar">{received.searchBox}</div>
      <ProTable<IdentityUserDelegationDto>
        {...listDefaults}
        aria-label="收到的委托"
        rowKey="id"
        columns={receivedColumns}
        {...received.queryProps}
      />
    </Space>
  );
};

function CreateDelegation({ onCreated }: { onCreated: () => void }) {
  const { message } = App.useApp();
  const [targetUserId, setTargetUserId] = useState<string>();
  return (
    <Space wrap>
      <UserPicker value={targetUserId} onChange={setTargetUserId} />
      <Button
        type="primary"
        disabled={!targetUserId}
        onClick={async () => {
          if (!targetUserId) return;
          const start = new Date();
          const end = new Date(start.getTime() + DEFAULT_DELEGATION_MS);
          try {
            await createDelegation({
              targetUserId,
              startTime: start.toISOString(),
              endTime: end.toISOString(),
            });
          } catch (error) {
            if (isNotFound(error)) {
              setTargetUserId(undefined);
              message.warning('员工不存在或已超出可见范围，请重新选择。');
            }
            return;
          }
          message.success(`已创建 ${DEFAULT_DELEGATION_DAYS} 天委托`);
          onCreated();
        }}
      >
        委托 {DEFAULT_DELEGATION_DAYS} 天
      </Button>
    </Space>
  );
}

const SEARCH_DEBOUNCE_MS = 300;

const UserPicker: React.FC<{
  value?: string;
  onChange: (id?: string) => void;
}> = ({ value, onChange }) => {
  const [options, setOptions] = useState<{ label: string; value: string }[]>(
    [],
  );
  const debounceRef = useRef<ReturnType<typeof setTimeout> | undefined>(
    undefined,
  );
  const searchSeqRef = useRef(0);

  useEffect(() => () => clearTimeout(debounceRef.current), []);

  const handleSearch = (keyword: string) => {
    clearTimeout(debounceRef.current);
    const seq = ++searchSeqRef.current;
    debounceRef.current = setTimeout(async () => {
      try {
        const result = await searchUserOptions(keyword, 10);
        if (seq !== searchSeqRef.current) return;
        setOptions((result.items ?? []).map(userOption));
      } catch {}
    }, SEARCH_DEBOUNCE_MS);
  };

  return (
    <Select
      aria-label="被委托人"
      showSearch={{ filterOption: false, onSearch: handleSearch }}
      placeholder="搜索并选择被委托人"
      style={{ width: 280 }}
      value={value}
      options={options}
      onChange={(v) => onChange(v)}
      allowClear
    />
  );
};

export default DelegationTab;
