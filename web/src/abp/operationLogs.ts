import { type GridQuery, postGridQuery } from './gridQuery';

export type OperationLogDto = {
  id: string;
  userId?: string | null;
  userName?: string | null;
  type: string;
  subType: string;
  bizId?: string | null;
  action?: string | null;
  extra?: string | null;
  success: boolean;
  errorMessage?: string | null;
  requestMethod?: string | null;
  requestUrl?: string | null;
  clientIpAddress?: string | null;
  ipLocation?: string | null;
  userAgent?: string | null;
  correlationId?: string | null;
  duration: number;
  executionTime: string;
};

export function queryOperationLogs(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<OperationLogDto>(
    '/api/app/operation-log/query',
    input,
    signal,
  );
}
