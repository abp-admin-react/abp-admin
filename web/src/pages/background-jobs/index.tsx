import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { useAccess } from '@umijs/max';
import { App, Button, Popconfirm, Tag } from 'antd';
import type React from 'react';
import {
  abandonBackgroundJob,
  type BackgroundJobDto,
  deleteBackgroundJob,
  queryBackgroundJobs,
  retryBackgroundJob,
} from '@/abp/proModules';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

const BackgroundJobsPage: React.FC = () => {
  const access = useAccess();
  const { message } = App.useApp();

  const columns: ProColumns<BackgroundJobDto>[] = [
    { sorter: true, title: '作业名', dataIndex: 'jobName', ellipsis: true },
    {
      sorter: true,
      title: '已放弃',
      dataIndex: 'isAbandoned',
      valueType: 'select',
      valueEnum: {
        true: { text: '是' },
        false: { text: '否' },
      },
      render: (_, record) =>
        record.isAbandoned ? <Tag color="red">已放弃</Tag> : <Tag>排队中</Tag>,
    },
    { sorter: true, title: '重试次数', dataIndex: 'tryCount' },
    {
      sorter: true,
      title: '下次执行',
      dataIndex: 'nextTryTime',
      valueType: 'dateTime',
    },
    {
      sorter: true,
      title: '创建时间',
      dataIndex: 'creationTime',
      valueType: 'dateTime',
    },
    {
      sorter: true,
      title: '完成时间',
      dataIndex: 'completionTime',
      valueType: 'dateTime',
    },
    {
      fixed: 'right' as const,
      title: '操作',
      valueType: 'option',
      hideInTable:
        !access.canRetryBackgroundJobs &&
        !access.canAbandonBackgroundJobs &&
        !access.canDeleteBackgroundJobs,
      render: (_, record) => [
        record.isAbandoned && access.canRetryBackgroundJobs ? (
          <Button
            type="link"
            size="small"
            style={{ paddingInline: 0 }}
            key="retry"
            onClick={async () => {
              await retryBackgroundJob(record.id);
              message.success('已重新入队');
              grid.refresh();
            }}
          >
            重试
          </Button>
        ) : !record.isAbandoned && access.canAbandonBackgroundJobs ? (
          <Button
            type="link"
            size="small"
            style={{ paddingInline: 0 }}
            danger
            key="abandon"
            onClick={async () => {
              await abandonBackgroundJob(record.id);
              message.success('已放弃');
              grid.refresh();
            }}
          >
            放弃
          </Button>
        ) : null,
        access.canDeleteBackgroundJobs && (
          <Popconfirm
            key="delete"
            title="确认删除该作业？"
            onConfirm={async () => {
              await deleteBackgroundJob(record.id);
              message.success('已删除');
              grid.refresh();
            }}
          >
            <Button
              type="link"
              size="small"
              style={{ paddingInline: 0 }}
              danger
            >
              删除
            </Button>
          </Popconfirm>
        ),
      ],
    },
  ];
  const grid = useProQuery<BackgroundJobDto>(queryBackgroundJobs, {
    name: '后台队列',
    remember: true,
    columns,
    kinds: { isAbandoned: 'boolean', tryCount: 'number' },
  });

  return (
    <PageContainer>
      <div className="admin-table-toolbar">{grid.searchBox}</div>
      <ProTable<BackgroundJobDto>
        {...listDefaults}
        columns={columns}
        {...grid.queryProps}
        aria-label="后台队列"
        rowKey="id"
      />
    </PageContainer>
  );
};

export default BackgroundJobsPage;
