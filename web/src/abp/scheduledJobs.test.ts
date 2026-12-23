import { beforeEach, expect, it, vi } from 'vitest';
import {
  createScheduledJob,
  deleteScheduledJob,
  getJobTypes,
  previewCron,
  queryExecutions,
  queryScheduledJobs,
  setJobEnabled,
  triggerJob,
  updateScheduledJob,
} from './scheduledJobs';

const request = vi.hoisted(() => vi.fn());
vi.mock('@umijs/max', () => ({ request }));
const base = '/api/app/scheduled-job';
beforeEach(() => {
  request.mockReset().mockResolvedValue({});
});

it('名称、备注和参数随表单保存，启停与触发走独立操作', async () => {
  const input = {
    name: '审计清理',
    description: '清理到期的日志',
    cronExpression: '0 0 3 * * ?',
    payload: '{}',
  };
  const create = {
    ...input,
    jobType: 'AbpAdmin.AuditLogCleanup',
    isEnabled: false,
  };
  await createScheduledJob(create);
  await updateScheduledJob('123', input);
  await setJobEnabled('123', false);
  await triggerJob('123');
  await deleteScheduledJob('123');
  expect(request.mock.calls).toEqual([
    [base, { method: 'POST', data: create }],
    [`${base}/123`, { method: 'PUT', data: input }],
    [
      `${base}/123/set-enabled`,
      { method: 'POST', params: { IsEnabled: false } },
    ],
    [`${base}/123/trigger`, { method: 'POST' }],
    [`${base}/123`, { method: 'DELETE' }],
  ]);
});

it('可按中文备注查作业，历史请求带上对应作业和取消信号', async () => {
  const query = {
    skipCount: 0,
    maxResultCount: 20,
    keyword: '到期的日志',
    filters: [],
    sort: [],
  };
  const signal = new AbortController().signal;
  await queryScheduledJobs(query, signal);
  await queryExecutions('a/b', query, signal);
  const options = {
    method: 'POST',
    signal,
    data: query,
    skipErrorHandler: true,
  };
  expect(request.mock.calls).toEqual([
    [`${base}/query`, options],
    [`${base}/a%2Fb/query-executions`, options],
  ]);
});

it('类型加载与 Cron 预览沿用后端路由和参数名', async () => {
  await getJobTypes();
  await previewCron('0 0 3 * * ?');
  expect(request.mock.calls).toEqual([
    [`${base}/job-types`, { skipErrorHandler: true }],
    [
      `${base}/preview-cron`,
      { method: 'POST', params: { CronExpression: '0 0 3 * * ?' } },
    ],
  ]);
});
