import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { GridQuery } from './gridQuery';
import {
  downloadExportFile,
  exportIdentityUserQuery,
  getUserExportFiles,
  queryIdentityUsers,
  searchUserOptions,
} from './identity';
import { userOptionLabel } from './userNickname';

const { request } = vi.hoisted(() => ({ request: vi.fn() }));
vi.mock('@umijs/max', () => ({ history: { replace: vi.fn() }, request }));

const query: GridQuery = {
  skipCount: 0,
  maxResultCount: 20,
  keyword: 'alice',
  filters: [
    {
      field: 'isLocked',
      join: 'and',
      conditions: [{ op: 'eq', value: 'false' }],
    },
  ],
  sort: [{ field: 'creationTime', direction: 'desc' }],
};

describe('用户网格 API', () => {
  beforeEach(() => {
    request.mockReset();
  });
  afterEach(() => vi.restoreAllMocks());

  it('按昵称检索使用网格权限范围，同昵称用邮箱或用户 ID 区分', async () => {
    request.mockResolvedValue({ items: [], totalCount: 0 });
    await searchUserOptions(' 同名 ', 10);
    expect(request).toHaveBeenCalledWith(
      '/api/app/identity-user-search/query',
      {
        method: 'POST',
        data: {
          keyword: '同名',
          skipCount: 0,
          maxResultCount: 10,
          filters: [],
          sort: [{ field: 'nickname', direction: 'asc' }],
        },
      },
    );
    const user = {
      id: 'first',
      userName: 'old-login',
      nickname: '同名',
      email: 'first@example.org',
    };
    expect(userOptionLabel(user)).toBe('同名 (first@example.org)');
    expect(userOptionLabel({ ...user, canViewContact: false })).toBe(
      '同名 (first)',
    );
    expect(
      userOptionLabel({ ...user, id: 'second', email: 'f***@example.org' }),
    ).toBe('同名 (second)');
    expect(userOptionLabel({ ...user, nickname: null })).toBe(
      'old-login (first@example.org)',
    );
    const oldEmailLogin = {
      ...user,
      nickname: null,
      userName: 'private@example.org',
      email: 'p***@example.org',
    };
    expect(userOptionLabel(oldEmailLogin)).toBe('未设置昵称 (first)');
    expect(userOptionLabel({ ...oldEmailLogin, id: 'second', email: '' })).toBe(
      '未设置昵称 (second)',
    );
  });

  it('远程数据源请求使用用户搜索服务并透传中止信号', async () => {
    const signal = new AbortController().signal;
    const result = { items: [], totalCount: 15 };
    request.mockResolvedValue(result);
    await expect(queryIdentityUsers(query, signal)).resolves.toEqual(result);
    expect(request).toHaveBeenCalledWith(
      '/api/app/identity-user-search/query',
      {
        method: 'POST',
        data: query,
        signal,
        skipErrorHandler: true,
      },
    );
  });

  it('用相同查询导出 Excel 并触发浏览器下载', async () => {
    const contentType =
      'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet';
    const file = new Blob(['demo-xlsx'], { type: contentType });
    request.mockResolvedValue({
      status: 200,
      headers: { 'content-type': contentType },
      data: file,
    });
    const url = vi
      .spyOn(URL, 'createObjectURL')
      .mockReturnValue('blob:user-export');
    const downloads: { href: string; name: string }[] = [];
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      downloads.push({ href: this.href, name: this.download });
    });
    vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => {});
    await expect(exportIdentityUserQuery(query)).resolves.toMatchObject({
      isQueued: false,
    });
    expect(request).toHaveBeenCalledExactlyOnceWith(
      '/api/app/identity-user-admin/export-query',
      {
        method: 'POST',
        data: query,
        responseType: 'blob',
        getResponse: true,
      },
    );
    expect(url).toHaveBeenCalledWith(file);
    expect(downloads).toEqual([
      { href: 'blob:user-export', name: expect.stringMatching(/\.xlsx$/i) },
    ]);
  });

  it('大结果集读取排队通知，不下载 JSON 或二次提交任务', async () => {
    const queued = { isQueued: true, message: '导出任务已排队' };
    request.mockResolvedValue({
      status: 202,
      headers: { 'content-type': 'application/json; charset=utf-8' },
      data: new Blob([JSON.stringify(queued)], { type: 'application/json' }),
    });
    const download = vi.spyOn(HTMLAnchorElement.prototype, 'click');
    await expect(exportIdentityUserQuery(query)).resolves.toEqual(queued);
    expect(request).toHaveBeenCalledTimes(1);
    expect(download).not.toHaveBeenCalled();
  });

  it('显式后台导出传递标志和完整筛选，不会再次发起同步下载', async () => {
    request.mockResolvedValue({
      status: 202,
      data: new Blob(['{"isQueued":true}'], { type: 'application/json' }),
    });
    await expect(exportIdentityUserQuery(query, true)).resolves.toEqual({
      isQueued: true,
    });
    expect(request).toHaveBeenCalledExactlyOnceWith(
      '/api/app/identity-user-admin/export-query',
      expect.objectContaining({
        method: 'POST',
        data: query,
        params: { background: true },
      }),
    );
  });

  const history = {
    id: 'file/1',
    fileName: 'employees.xlsx',
    creationTime: '2026-10-28T06:12:00Z',
  };

  it('历史文件列表及下载使用当前管理端请求，保留文件名', async () => {
    const signal = new AbortController().signal;
    const file = new Blob(['xlsx'], {
      type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
    });
    request.mockResolvedValueOnce([history]).mockResolvedValueOnce(file);
    const url = vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:export');
    let name: string | undefined;
    vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (
      this: HTMLAnchorElement,
    ) {
      name = this.download;
    });
    const [exported] = await getUserExportFiles(signal);
    await downloadExportFile(exported, signal);
    expect(request).toHaveBeenNthCalledWith(
      1,
      '/api/app/identity-user-admin/export-files',
      expect.objectContaining({ method: 'GET', signal }),
    );
    expect(request).toHaveBeenNthCalledWith(
      2,
      '/api/app/identity-user-admin/export-file/file%2F1',
      expect.objectContaining({ method: 'GET', responseType: 'blob', signal }),
    );
    expect(url).toHaveBeenCalledWith(file);
    expect(name).toBe('employees.xlsx');
  });

  it('拒绝下载、非 Excel 响应和离开页面后迟到的文件均不触发浏览器保存', async () => {
    const url = vi.spyOn(URL, 'createObjectURL').mockClear();
    const controller = new AbortController();
    const denied = { response: { status: 403 } };
    const html = new Blob(['登录'], { type: 'text/html' });
    request
      .mockRejectedValueOnce(denied)
      .mockResolvedValueOnce(html)
      .mockResolvedValueOnce({ status: 200, data: html })
      .mockResolvedValueOnce(
        new Blob(['xlsx'], {
          type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
        }),
      );
    await expect(downloadExportFile(history, controller.signal)).rejects.toBe(
      denied,
    );
    await expect(
      downloadExportFile(history, controller.signal),
    ).rejects.toThrow(/Excel/);
    await expect(exportIdentityUserQuery(query)).rejects.toThrow(/Excel/);
    const pending = downloadExportFile(history, controller.signal);
    controller.abort();
    await pending;
    expect(url).not.toHaveBeenCalled();
  });
});
