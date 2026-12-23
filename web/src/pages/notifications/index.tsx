import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { useModel } from '@umijs/max';
import { App, Button, Checkbox, Popconfirm, Tag } from 'antd';
import React, { useState } from 'react';
import type { GridQuery } from '@/abp/gridQuery';
import {
  type NotificationListItem,
  queryNotifications,
  retryNotification,
} from '@/abp/notificationManagement';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import UserNameWithId from '@/components/UserNameWithId';

import { useDictionary } from '@/hooks/useDictionary';
import FrameworkConfiguration from '@/pages/settings/FrameworkConfiguration';
import NotificationDetailDrawer from './components/NotificationDetail';
import SendNotificationForm from './components/SendNotificationForm';
import StatusTag from './components/StatusTag';

const NotificationsPage: React.FC<{ configurationEntry?: React.ReactNode }> = ({
  configurationEntry,
}) => {
  const { initialState } = useModel('@@initialState');
  const actor = initialState?.currentUser?.userid;
  const session = actor
    ? {
        expectedUserId: actor,
        expectedTenantId: initialState?.currentTenant?.id ?? null,
      }
    : undefined;
  const { message } = App.useApp();
  const [detailId, setDetailId] = useState<string>();
  const [detailOpen, setDetailOpen] = useState(false);
  const [sendOpen, setSendOpen] = useState(false);
  const [includeRetries, setIncludeRetries] = useState(false);
  const methodDict = useDictionary('NotificationMethod');

  const gridQuery = React.useCallback(
    (input: GridQuery, signal: AbortSignal) =>
      queryNotifications(includeRetries, input, signal),
    [includeRetries],
  );
  const columns: ProColumns<NotificationListItem>[] = [
    {
      sorter: true,
      title: '创建时间',
      dataIndex: 'creationTime',
      valueType: 'dateTime',
      render: (_, record) => new Date(record.creationTime).toLocaleString(),
    },
    {
      sorter: true,
      title: '渠道',
      dataIndex: 'notificationMethod',
      valueType: 'select',
      valueEnum: Object.fromEntries(
        methodDict.options.map((o) => [o.value, String(o.label)]),
      ),
      render: (_, record) => {
        const item = methodDict.options.find(
          (o) => o.value === record.notificationMethod,
        );
        return <Tag>{item?.label ?? record.notificationMethod}</Tag>;
      },
    },
    {
      sorter: true,
      title: '接收人',
      dataIndex: 'userName',
      render: (_, row) => (
        <UserNameWithId id={row.userId} name={row.userName} />
      ),
    },
    {
      sorter: true,
      title: '状态',
      dataIndex: 'finalSuccess',
      valueEnum: { true: '成功', false: '失败', pending: '待发送' },
      valueType: 'select',
      render: (_, record) => <StatusTag success={record.finalSuccess} />,
    },
    {
      sorter: true,
      title: '重试次数',
      dataIndex: 'retryCount',
      width: 90,
    },
    {
      sorter: true,
      title: '失败原因',
      dataIndex: 'failureReason',
      ellipsis: true,
      render: (_, record) => record.failureReason ?? '—',
    },
    {
      fixed: 'right' as const,
      title: '操作',
      valueType: 'option',
      width: 150,
      render: (_, record) => [
        <Button
          key="detail"
          type="link"
          size="small"
          onClick={() => {
            setDetailId(record.id);
            setDetailOpen(true);
          }}
        >
          详情
        </Button>,
        session &&
        !record.retryForNotificationId &&
        record.finalSuccess === false ? (
          <Popconfirm
            key="retry"
            title="再次发送这条失败通知？"
            okText="确认重试"
            cancelText="取消"
            onConfirm={async () => {
              await retryNotification(record.id, session);
              message.success('已创建重试，稍后可在详情查看尝试链');
              grid.refresh();
            }}
          >
            <Button type="link" size="small">
              重试
            </Button>
          </Popconfirm>
        ) : null,
      ],
    },
  ];
  const grid = useProQuery<NotificationListItem>(gridQuery, {
    name: '发送记录',
    remember: true,
    columns,
    kinds: { creationTime: 'date', retryCount: 'number' },
    scope: JSON.stringify(includeRetries),
  });

  return (
    <PageContainer extra={configurationEntry}>
      <div className="admin-table-toolbar">
        {grid.searchBox}
        <Checkbox
          checked={includeRetries}
          onChange={(event) => setIncludeRetries(event.target.checked)}
        >
          包含重试记录
        </Checkbox>
        <Button
          type="primary"
          disabled={!session}
          onClick={() => setSendOpen(true)}
        >
          发送通知 / 公告
        </Button>
      </div>
      <ProTable<NotificationListItem>
        {...listDefaults}
        aria-label="发送记录"
        rowKey="id"
        columns={columns}
        {...grid.queryProps}
      />

      <NotificationDetailDrawer
        id={detailId}
        open={detailOpen}
        onClose={() => setDetailOpen(false)}
      />
      {session && (
        <SendNotificationForm
          session={session}
          open={sendOpen}
          onOpenChange={setSendOpen}
          onSent={() => grid.refresh()}
        />
      )}
    </PageContainer>
  );
};

export default function Page() {
  return (
    <FrameworkConfiguration owner="notification">
      {(configurationEntry) => (
        <NotificationsPage configurationEntry={configurationEntry} />
      )}
    </FrameworkConfiguration>
  );
}
