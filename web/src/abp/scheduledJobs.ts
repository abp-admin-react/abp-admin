import { request } from '@umijs/max';
import { type GridQuery, postGridQuery } from './gridQuery';

const base = '/api/app/scheduled-job';

export interface ScheduledJob {
  id: string;
  name: string;
  displayName: string;
  jobType: string;
  cronExpression: string;
  isEnabled: boolean;
  description?: string | null;
  payload?: string | null;
  lastRunTime?: string | null;
  lastRunSuccess?: boolean | null;
  lastRunMessage?: string | null;
  nextRunTime?: string | null;
}

export interface ScheduledJobExecution {
  id: string;
  scheduledJobId: string;
  startTime: string;
  endTime?: string | null;
  success: boolean;
  message?: string | null;
  durationMs: number;
  creationTime: string;
}

export interface JobTypeOption {
  jobType: string;
  displayName: string;
}

export interface CronPreview {
  isValid: boolean;
  errorMessage?: string | null;
  nextFireTimes: string[];
}

type JobInput = Pick<
  ScheduledJob,
  'name' | 'cronExpression' | 'description' | 'payload'
>;

export function createScheduledJob(
  data: JobInput & { jobType: string; isEnabled?: boolean },
) {
  return request<ScheduledJob>(base, { method: 'POST', data });
}

export function updateScheduledJob(id: string, data: JobInput) {
  return request<ScheduledJob>(`${base}/${encodeURIComponent(id)}`, {
    method: 'PUT',
    data,
  });
}

export function deleteScheduledJob(id: string) {
  return request<void>(`${base}/${encodeURIComponent(id)}`, {
    method: 'DELETE',
  });
}

export function setJobEnabled(id: string, isEnabled: boolean) {
  return request<ScheduledJob>(
    `${base}/${encodeURIComponent(id)}/set-enabled`,
    {
      method: 'POST',
      params: { IsEnabled: isEnabled },
    },
  );
}

export function triggerJob(id: string) {
  return request<void>(`${base}/${encodeURIComponent(id)}/trigger`, {
    method: 'POST',
  });
}

export function getJobTypes() {
  return request<{ items: JobTypeOption[] }>(`${base}/job-types`, {
    skipErrorHandler: true,
  });
}

export function previewCron(cronExpression: string) {
  return request<CronPreview>(`${base}/preview-cron`, {
    method: 'POST',
    params: { CronExpression: cronExpression },
  });
}

export function queryScheduledJobs(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<ScheduledJob>(`${base}/query`, input, signal);
}

export function queryExecutions(
  jobId: string,
  input: GridQuery,
  signal: AbortSignal,
) {
  return postGridQuery<ScheduledJobExecution>(
    `${base}/${encodeURIComponent(jobId)}/query-executions`,
    input,
    signal,
  );
}
