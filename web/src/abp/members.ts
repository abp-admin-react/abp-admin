import { request } from '@umijs/max';
import { type GridQuery, postGridQuery } from './gridQuery';

export type MemberRowDto = {
  id: string;
  nickname: string;
  maskedEmail: string;
  isEnabled: boolean;
  creationTime: string;
  version: string;
  isLinked: boolean;
  employeeId: string | null;
  employeeDisplayName?: string | null;
};
export type ChangeMemberStatusInput = {
  enabled: boolean | null;
  expectedVersion: string | null;
};
export type UnlinkMemberInput = {
  employeeId: string | null;
  expectedVersion: string | null;
};
export type MyMembershipDto = { memberId: string | null };
export type ConnectMemberInput = { code: string };

const directory = '/api/app/member-directory';
const membership = '/api/app/my-membership';

export function queryMembers(input: GridQuery, signal: AbortSignal) {
  return postGridQuery<MemberRowDto>(`${directory}/query`, input, signal);
}

export function changeMemberStatus(id: string, data: ChangeMemberStatusInput) {
  return request<void>(`${directory}/${encodeURIComponent(id)}/status`, {
    method: 'PUT',
    data,
  });
}

export function unlinkMember(id: string, data: UnlinkMemberInput) {
  return request<void>(`${directory}/${encodeURIComponent(id)}/unlink`, {
    method: 'POST',
    data,
  });
}

export function getMyMembership() {
  return request<MyMembershipDto>(membership);
}

export function connectMember(data: ConnectMemberInput) {
  return request<void>(`${membership}/connect`, { method: 'POST', data });
}
