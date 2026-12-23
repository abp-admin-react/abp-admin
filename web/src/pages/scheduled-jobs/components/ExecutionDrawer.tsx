import { type ProColumns, ProTable } from '@ant-design/pro-components';
import { Drawer, Tag } from 'antd';
import React from 'react';
import type { GridQuery } from '@/abp/gridQuery';
import {
  queryExecutions,
  type ScheduledJob,
  type ScheduledJobExecution,
} from '@/abp/scheduledJobs';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';

import { formatForDisplay } from '@/utils/time';

interface ExecutionDrawerProps {
  job?: ScheduledJob;
  onClose: () => void;
}

const ExecutionDrawer: React.FC<ExecutionDrawerProps> = ({ job, onClose }) => {
  const jobId = job?.id;
  const open = !!job;
  const gridQuery = React.useCallback(
    (input: GridQuery, signal: AbortSignal) =>
      jobId
        ? queryExecutions(jobId, input, signal)
        : Promise.resolve({ items: [], totalCount: 0 }),
    [jobId],
  );
  const columns: ProColumns<ScheduledJobExecution>[] = [
    {
      sorter: true,
      title: '开始时间',
      dataIndex: 'startTime',
      width: 165,
      render: (_, row) => formatForDisplay(row.startTime),
    },
    {
      sorter: true,
      title: '结果',
      dataIndex: 'success',
      width: 80,
      render: (_, row) =>
        row.success ? (
          <Tag color="green">成功</Tag>
        ) : (
          <Tag color="red">失败</Tag>
        ),
    },
    {
      sorter: true,
      title: '耗时',
      dataIndex: 'durationMs',
      width: 100,
      render: (_, row) => `${row.durationMs} ms`,
    },
    {
      sorter: true,
      title: '消息',
      dataIndex: 'message',
      ellipsis: true,
    },
  ];
  const grid = useProQuery<ScheduledJobExecution>(gridQuery, {
    scope: jobId,
    name: '执行历史',
    columns,
    kinds: { startTime: 'date', success: 'boolean', durationMs: 'number' },

    enabled: open && !!jobId,
  });

  return (
    <Drawer
      title={`执行历史 - ${job?.displayName || job?.name || ''}`}
      size={720}
      open={open}
      onClose={onClose}
      destroyOnHidden
    >
      <details style={{ marginBottom: 12, overflowWrap: 'anywhere' }}>
        <summary style={{ cursor: 'pointer' }}>调度配置</summary>作业类型{' '}
        {job?.jobType}
        <br />
        Cron {job?.cronExpression}
        {job?.description?.trim() && <div>备注 {job.description}</div>}
      </details>
      <div className="admin-table-toolbar">{grid.searchBox}</div>
      <ProTable<ScheduledJobExecution>
        {...listDefaults}
        key={jobId}
        aria-label="执行历史"
        rowKey="id"
        columns={columns}
        {...grid.queryProps}
      />
    </Drawer>
  );
};

export default ExecutionDrawer;
