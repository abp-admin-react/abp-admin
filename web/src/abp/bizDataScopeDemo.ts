import { type GridQuery, postGridQuery } from './gridQuery';
import { request } from '@umijs/max';

export type BizDataScopeDemoDto = {
  id: string;
  name: string;
  organizationUnitId?: string;
  creationTime: string;
  creatorId?: string;
};

export type CreateBizDataScopeDemoDto = {
  name: string;
  organizationUnitId?: string;
};

export async function createBizDataScopeDemo(data: CreateBizDataScopeDemoDto) {
  return request<BizDataScopeDemoDto>('/api/app/biz-data-scope-demo', {
    method: 'POST',
    data,
  });
}

export async function deleteBizDataScopeDemo(id: string) {
  return request(`/api/app/biz-data-scope-demo/${id}`, {
    method: 'DELETE',
  });
}

export function queryBizDataScopeDemos(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<BizDataScopeDemoDto>(
    '/api/app/biz-data-scope-demo/query',
    input,
    signal,
  );
}
