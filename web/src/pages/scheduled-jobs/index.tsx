import {
  PageContainer,
  type ProColumns,
  ProTable,
} from '@ant-design/pro-components';
import { useAccess } from '@umijs/max';
import { App, Button, Grid, Popconfirm, Switch, Tag } from 'antd';
import type React from 'react';
import { useCallback, useEffect, useState } from 'react';
import {
  createScheduledJob,
  deleteScheduledJob,
  getJobTypes,
  type JobTypeOption,
  queryScheduledJobs,
  type ScheduledJob,
  setJobEnabled,
  triggerJob,
  updateScheduledJob,
} from '@/abp/scheduledJobs';
import RowActions from '@/components/table/RowActions';
import { listDefaults, useProQuery } from '@/components/table/useProQuery';
import { formatForDisplay } from '@/utils/time';
import ExecutionDrawer from './components/ExecutionDrawer';
import ScheduledJobForm from './components/ScheduledJobForm';

const ScheduledJobsPage: React.FC = () => {
  const access = useAccess();
  const { message } = App.useApp();
  const compact = Grid.useBreakpoint().xs;
  const [historyJob, setHistoryJob] = useState<ScheduledJob>();
  const [jobTypes, setJobTypes] = useState<JobTypeOption[]>([]);

  const loadJobTypes = useCallback(async () => {
    try {
      const result = await getJobTypes();
      setJobTypes(result.items ?? []);
    } catch {
      message.error('加载作业类型失败，请刷新页面重试');
    }
  }, [message]);

  useEffect(() => {
    if (access.canCreateScheduledJobs || access.canUpdateScheduledJobs)
      loadJobTypes();
  }, [
    loadJobTypes,
    access.canCreateScheduledJobs,
    access.canUpdateScheduledJobs,
  ]);

  const columns: ProColumns<ScheduledJob>[] = [
    {
      sorter: true,
      title: '名称',
      dataIndex: 'name',
      width: compact ? 106 : 148,
      render: (_, job) => (
        <span title={job.name} style={{ overflowWrap: 'anywhere' }}>
          {job.displayName || job.name}
        </span>
      ),
    },
    {
      title: '备注',
      dataIndex: 'description',
      render: (_, job) => (
        <span style={{ whiteSpace: 'pre-line', overflowWrap: 'anywhere' }}>
          {job.description?.trim() || '—'}
        </span>
      ),
    },
    {
      sorter: true,
      title: '作业类型',
      dataIndex: 'jobType',
      hideInTable: true,
    },
    {
      sorter: true,
      title: 'cron 表达式',
      dataIndex: 'cronExpression',
      hideInTable: true,
    },
    {
      sorter: true,
      title: '启用',
      dataIndex: 'isEnabled',
      width: 76,
      render: (_, record) => (
        <Switch
          aria-label={`启用 ${record.displayName || record.name}`}
          checked={record.isEnabled}
          disabled={!access.canUpdateScheduledJobs}
          onChange={async (checked) => {
            await setJobEnabled(record.id, checked);
            message.success(checked ? '已启用' : '已停用');
            grid.refresh();
          }}
        />
      ),
    },
    {
      sorter: true,
      title: '上次结果',
      dataIndex: 'lastRunSuccess',
      width: 100,
      render: (_, record) => {
        if (
          record.lastRunSuccess === null ||
          record.lastRunSuccess === undefined
        ) {
          return '—';
        }
        return record.lastRunSuccess ? (
          <Tag color="green">成功</Tag>
        ) : (
          <Tag color="red">失败</Tag>
        );
      },
    },
    {
      sorter: true,
      title: '下次执行',
      dataIndex: 'nextRunTime',
      width: 108,
      valueType: 'dateTime',
      render: (_, row) => formatForDisplay(row.nextRunTime),
    },
    {
      sorter: true,
      title: '上次执行',
      dataIndex: 'lastRunTime',
      width: 108,
      valueType: 'dateTime',
      render: (_, row) => formatForDisplay(row.lastRunTime),
    },
    {
      key: compact ? 'mobile-actions' : 'actions',
      fixed: compact ? undefined : 'right',
      title: '操作',
      valueType: 'option',
      width: 132,
      render: (_, record) => (
        <RowActions name={record.displayName || record.name}>
          {[
            <Button
              type="link"
              size="small"
              key="history"
              onClick={() => {
                setHistoryJob(record);
              }}
            >
              历史
            </Button>,
            access.canUpdateScheduledJobs && (
              <ScheduledJobForm
                key="edit"
                title="编辑定时作业"
                trigger={
                  <Button type="link" size="small">
                    编辑
                  </Button>
                }
                jobTypes={jobTypes}
                initialValues={record}
                onFinish={async (values) => {
                  await updateScheduledJob(record.id, {
                    name: values.name,
                    cronExpression: values.cronExpression,
                    description: values.description,
                    payload: values.payload,
                  });
                  if (
                    values.isEnabled !== undefined &&
                    values.isEnabled !== record.isEnabled
                  ) {
                    await setJobEnabled(record.id, values.isEnabled);
                  }
                  message.success('已保存');
                  grid.refresh();
                  return true;
                }}
              />
            ),
            access.canTriggerScheduledJobs && record.isEnabled && (
              <Popconfirm
                key="trigger"
                title={`立即触发「${record.name}」一次？`}
                description="不影响原有 cron 计划"
                onConfirm={async () => {
                  await triggerJob(record.id);
                  message.loading({
                    content: '已提交触发，结果以列表为准',
                    key: record.id,
                    duration: 2,
                  });
                }}
              >
                <Button type="link" size="small">
                  立即触发
                </Button>
              </Popconfirm>
            ),

            access.canDeleteScheduledJobs && (
              <Popconfirm
                key="delete"
                title={`删除定时作业「${record.name}」？`}
                onConfirm={async () => {
                  await deleteScheduledJob(record.id);
                  message.success('已删除');
                  grid.refresh();
                }}
              >
                <Button type="link" size="small" danger>
                  删除
                </Button>
              </Popconfirm>
            ),
          ]}
        </RowActions>
      ),
    },
  ];
  const grid = useProQuery<ScheduledJob>(queryScheduledJobs, {
    name: '定时作业',
    columns,
    remember: true,
    search: { placeholder: '搜索名称、备注、类型或 Cron' },
    kinds: { isEnabled: 'boolean', lastRunSuccess: 'boolean' },
  });

  return (
    <PageContainer>
      <div className="admin-table-toolbar">
        {grid.searchBox}
        {access.canCreateScheduledJobs && (
          <ScheduledJobForm
            key="create"
            title="新建定时作业"
            trigger={<Button type="primary">新建作业</Button>}
            jobTypes={jobTypes}
            onFinish={async (values) => {
              if (!values.jobType) {
                message.error('请选择作业类型');
                return false;
              }
              await createScheduledJob({
                name: values.name,
                jobType: values.jobType,
                cronExpression: values.cronExpression,
                isEnabled: values.isEnabled,
                description: values.description,
                payload: values.payload,
              });
              message.success('已创建');
              grid.refresh();
              return true;
            }}
          />
        )}
      </div>
      <ProTable<ScheduledJob>
        {...listDefaults}
        columns={columns}
        {...grid.queryProps}
        aria-label="定时作业"
        tableLayout="fixed"
        scroll={{ x: compact ? 824 : 860 }}
        rowKey="id"
      />

      <ExecutionDrawer
        job={historyJob}
        onClose={() => setHistoryJob(undefined)}
      />
    </PageContainer>
  );
};

export default ScheduledJobsPage;
