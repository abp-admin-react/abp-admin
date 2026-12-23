import type { CustomerRequestFn, CustomerRequestOptions } from './request';

export type ClientBizProjectDto = {
  id: string;
  name: string;
  description: string | null;
};

type CustomerCallOptions = Pick<
  CustomerRequestOptions,
  'display' | 'skipErrorHandler' | 'signal' | 'timeoutMs'
>;

const PROJECTS_URL = '/api/client/biz-template/projects';

export function getClientBizProjectList(
  request: CustomerRequestFn,
  options?: CustomerCallOptions,
): Promise<ClientBizProjectDto[]> {
  return request<ClientBizProjectDto[]>(PROJECTS_URL, {
    method: 'GET',
    ...options,
  });
}

export function getClientBizProject(
  request: CustomerRequestFn,
  id: string,
  options?: CustomerCallOptions,
): Promise<ClientBizProjectDto> {
  return request<ClientBizProjectDto>(
    `${PROJECTS_URL}/${encodeURIComponent(id)}`,
    {
      method: 'GET',
      ...options,
    },
  );
}
